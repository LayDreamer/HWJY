#requires -Version 7.5
# Local A06 only. Install leaves the dedicated DB stopped. Check never logs a user in.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Root,
    [Parameter(Mandatory)][ValidateSet('Install','Start','Check','Stop')][string]$Action
)
$ErrorActionPreference='Stop'
$base=[IO.Path]::GetFullPath($PSScriptRoot)
if (![IO.Path]::IsPathFullyQualified($Root) -or $env:DOCKER_HOST -or $env:HWJY_FORMAL_PROFILE -or
    $env:HWJY_G1_LOCAL -or $env:HWJY_CT_LAB -or $env:HWJY_A04_LOCAL -or $env:HWJY_A05_LAB -or
    $env:HWJY_PUB01 -or $env:ADMINCORE_ENABLE_P0_ACCEPTANCE_FIXTURES -or
    ($env:HWJY_I01 -and $env:HWJY_I01 -cne 'A06') -or
    (@($env:ASPNETCORE_ENVIRONMENT,$env:DOTNET_ENVIRONMENT) | Where-Object {$_ -and $_ -cne 'Development'})) {
    throw 'Only the I01 A06 local Development profile is supported'
}
$Root=[IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Root))
if (!$Root.StartsWith($base+'\',[StringComparison]::OrdinalIgnoreCase)) {throw 'Root must be inside this I01 directory'}
function Confirm-A06Path([string]$Path) {
    $cursor=[IO.Path]::GetFullPath($Path)
    if (!$cursor.StartsWith($base+'\',[StringComparison]::OrdinalIgnoreCase)) {throw 'Outside I01'}
    while ($cursor -ne $base) {
        if (([IO.File]::GetAttributes($cursor) -band [IO.FileAttributes]::ReparsePoint) -or [IO.Directory]::Exists("$cursor/.git") -or [IO.File]::Exists("$cursor/.git")) {throw 'Unexpected junction or working tree'}
        $cursor=[IO.Path]::GetDirectoryName($cursor)
    }
}
Confirm-A06Path "$Root/Source"
$reference="$base/Unified.json"
if ((Get-FileHash -LiteralPath $reference).Hash -cne '83E69B3010E55260A964153231F08E4A0D2A4CC4FD01977DCD5E86BC31EBF55B') {throw 'A06 frozen inventory mismatch'}
$manifest=Get-Content -LiteralPath $reference -Raw -Encoding utf8 | ConvertFrom-Json -AsHashtable
$existing=$Root -eq "$base\F6"
if(!$existing -and ($Root.Substring($base.Length+1) -notmatch '^(?:[a-z0-9_-]{1,20}\\)?T6$' -or $Root.Substring($base.Length+1) -match '^(Source|kit|F6|A0[3-6]|T[3-6]|Base|Common)\\')){
    throw 'Expected a fresh I01/<run>/T6 or the existing F6'
}
$disk=[IO.DriveInfo]::new([IO.Path]::GetPathRoot($Root))
$runtime=if($existing){$Root}else{"$Root\A06Runtime"}
$src="$runtime\Source"
$lab="$runtime\Lab"
$hostBin="$src/src/modules/admin/ZhonTai.Admin.Host/bin/Release/net10.0/ZhonTai.Admin.Host.dll"
$web="$src/ui/zhontai.ui.admin.vue3"
$xml='src/platform/ZhonTai.Plugin.Lazy.SlideCaptcha.Core/ZhonTai.Plugin.Lazy.SlideCaptcha.Core.xml'
function Confirm-A06Inventory([string]$Folder,[switch]$Compiled) {
    Confirm-A06Path $Folder
    foreach($item in $manifest.GetEnumerator()){
        if($Action -eq 'Stop' -and !$item.Key.StartsWith('tools/m02lab/')){continue}
        $path=[IO.Path]::GetFullPath("$Folder/$($item.Key)")
        Confirm-A06Path $path
        $hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([IO.File]::ReadAllBytes($path)))
        # The SDK emits this one documentation file in-place during the original Release build.
        if($Compiled -and $item.Key -ceq $xml -and $hash -eq 'E425F518821368950C13DF3649110030F2628CB3F4B5A2F2BC6C4563DD8E9D43'){continue}
        if($hash -ne $item.Value){throw "Unexpected A06 file $($item.Key)"}
    }
}
function Invoke-A06Command([string]$Name,[string[]]$Parts,[string]$Working=$src) {
    $file=Join-Path $run "$Name.log"
    $exe=$Parts[0]
    $argsList=$Parts[1..($Parts.Count-1)]
    if($exe -eq 'pwsh'){
        $proc=Start-Process -FilePath pwsh -ArgumentList $argsList -WorkingDirectory $Working -WindowStyle Hidden -PassThru -RedirectStandardOutput $file -RedirectStandardError "$file.err"
        $proc.WaitForExit()
        $exit=$proc.ExitCode
    }else{
        Push-Location -LiteralPath $Working
        try {& $exe @argsList *> $file; $exit=$LASTEXITCODE}finally{Pop-Location}
    }
    [ordered]@{utc=[DateTime]::UtcNow;step=$Name;exit=$exit}|ConvertTo-Json -Compress|Add-Content -LiteralPath "$run/steps.jsonl"
    if($exit -ne 0){throw "A06 $Name failed. Inspect the local log in $run"}
}
function Invoke-A06LabStep([string]$Name) {
    Invoke-A06Command $Name @('pwsh','-NoProfile','-File','tools/m02lab/Lab.ps1','-Action',$Name,'-EnableLocal')
}
function Get-A06State {
    Confirm-A06Path $lab
    $s=Get-Content -LiteralPath "$lab/state.json" -Raw | ConvertFrom-Json
    if($s.tag -cnotmatch '^m02-[0-9a-f]{12}$' -or $s.path -ne $lab -or $s.id -cnotmatch '^[0-9a-f]{64}$' -or !$s.created) {throw 'Unexpected A06 lab identity'}
    $ports=@($s.api,$s.grpc,$s.web,$s.port)
    if (@($ports|Sort-Object -Unique).Count -ne 4 -or @($ports|Where-Object {$_ -lt 20000 -or $_ -gt 65535 -or $_ -in 33306,33307}).Count){throw 'Invalid trial ports'}
    return $s
}
function Test-A06Child([ValidateSet('api','web')][string]$Kind) {
    $file="$lab/$Kind.pid.json"
    if (!(Test-Path -LiteralPath $file)){return $false}
    $meta=Get-Content -LiteralPath $file -Raw|ConvertFrom-Json
    if ($meta.tag -cne $state.tag){throw 'Unexpected PID owner'}
    $proc=Get-Process -Id $meta.pid -ErrorAction SilentlyContinue
    if (!$proc){return $false}
    $actual=$proc.StartTime.ToUniversalTime().Ticks.ToString()
    $stamp=if($Kind -eq 'api'){$meta.start}else{$meta.ticks}
    if($actual -ne $stamp){return $false}
    if(($Kind -eq 'api' -and $proc.ProcessName -ne 'dotnet') -or
       ($Kind -eq 'web' -and ($proc.ProcessName -ne 'node' -or $proc.Path -ne $meta.path))){throw 'Unexpected process identity'}
    $listeners=@(Get-NetTCPConnection -State Listen -OwningProcess $proc.Id -ErrorAction Stop)
    if(@($listeners|Where-Object LocalAddress -ne '127.0.0.1').Count -or $state.$Kind -notin $listeners.LocalPort -or
       ($Kind -eq 'api' -and ($listeners.Count -ne 2 -or $state.grpc -notin $listeners.LocalPort))) {throw 'A06 listener ownership mismatch'}
    return $true
}
function Confirm-A06Ready {
    if(!(Test-A06Child api) -or !(Test-A06Child web)){throw 'Both owned processes are required'}
    $origin="http://127.0.0.1:$($state.api)"
    $site="http://127.0.0.1:$($state.web)"
    $opts=@{NoProxy=$true;MaximumRedirection=0;TimeoutSec=20}
    if((Invoke-WebRequest "$origin/health/ready" @opts).StatusCode -ne 200){throw 'API health failed'}
    $spec=Invoke-RestMethod "$origin/doc/admin/swagger/admin/swagger.json" @opts
    $paths=@($spec.paths.PSObject.Properties.Name)
    if(@($paths|Where-Object {$_ -like '/api/admin/campaign-design/*'}).Count -ne 9 -or
        @($paths|Where-Object {$_ -match '/(code-trace|stocktake|unit-review|catalog|nanda)/'}).Count){throw 'Unexpected A06 routes'}
    foreach($name in 'edit','review','authorize') {
        $headers=@($spec.paths."/api/admin/campaign-design/$name".post.parameters|Where-Object { $_.in -eq 'header' -and $_.name -ceq 'Idempotency-Key' -and $_.required -and $_.schema.format -eq 'uuid' })
        if($headers.Count -ne 1){throw 'Missing A06 key contract'}
    }
    if(!(Invoke-WebRequest "$site/env.config.js" @opts).Content.Contains($origin)){throw 'Unexpected A06 Web binding'}
    "A06 verified, 9 routes, 3 mandatory keys, Web $site/platform/system/campaign-design API $origin" | Tee-Object -FilePath "$run/ready.txt"
}
function Stop-A06Owned {
    if(Test-A06Child web){Invoke-A06Command WebStop @('pwsh','-NoProfile','-File','tools/m02lab/Web.ps1','-EnableLocal','-Stop')}
    if(Test-A06Child api){Invoke-A06LabStep StopApi}
    Invoke-A06LabStep Pause
    $proof=Get-Content -LiteralPath "$run/Pause.log" -Raw
    if(!$proof.Contains('database client connections=0') -or !$proof.Contains('exit 0, no OOM')){throw 'Unconfirmed database exit'}
    'A06 stopped, clients=0, MySQL exit=0, no OOM. Volume retained.'
}
$gate=[Threading.Mutex]::new($false,('Local\I01-A06-'+[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Root.ToUpperInvariant())))))
$locked=$false
try {
    try {$locked=$gate.WaitOne(0)}catch [Threading.AbandonedMutexException]{$locked=$true}
    if(!$locked){throw 'Another A06 action is active for this root'}
    if (!$existing -and (Test-Path -LiteralPath "$Root/Lab")){throw 'Use a new isolated copy or F6'}
    if ($Action -eq 'Install' -and !$existing -and !(Test-Path -LiteralPath "$lab/state.json") -and $disk.AvailableFreeSpace -lt 4GB){throw 'Reserve at least 4 GiB for standalone offline setup'}
    if ($Action -eq 'Install' -and !$existing -and !(Test-Path -LiteralPath $runtime)){
        Confirm-A06Inventory "$Root\Source"
        [IO.Directory]::CreateDirectory($src)|Out-Null
        foreach($item in $manifest.Keys){
            $path=[IO.Path]::GetFullPath("$src/$item")
            [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))|Out-Null
            [IO.File]::Copy("$Root/Source/$item",$path,$false)
        }
    }
    Confirm-A06Inventory $src -Compiled
    $logRoot="$runtime\Local6"
    [IO.Directory]::CreateDirectory($logRoot)|Out-Null
    Confirm-A06Path $logRoot
    $run=Join-Path $logRoot "$Action-$(Get-Date -Format yyyyMMdd-HHmmss)-$([guid]::NewGuid().ToString('N').Substring(0,8))"
    [IO.Directory]::CreateDirectory($run)|Out-Null
    Write-Host "A06 $Action local evidence $run"
    if($Action -eq 'Install' -and !(Test-Path -LiteralPath "$lab/state.json")){
        if($existing -or (Test-Path -LiteralPath $lab)){throw 'Do not overwrite existing state'}
        Invoke-A06Command Restore @('dotnet','restore','src/modules/admin/ZhonTai.Admin.Host/ZhonTai.Admin.Host.csproj','-p:NuGetAudit=false','--source',"$env:USERPROFILE/.nuget/packages",'-m:1','--tl:off')
        Invoke-A06Command Release @('dotnet','build','src/modules/admin/ZhonTai.Admin.Host/ZhonTai.Admin.Host.csproj','-c','Release','--no-restore','-m:1','-nodeReuse:false','--tl:off')
        if($disk.AvailableFreeSpace -lt 2GB){throw 'Not enough space for the Web and lab packages'}
        Invoke-A06Command Offline @('pnpm.cmd','install','--offline','--frozen-lockfile','--package-import-method=copy') $web
        if($disk.AvailableFreeSpace -lt 1GB){throw 'Not enough space for the lab'}
        try {Invoke-A06LabStep Init}
        finally {
            if(Test-Path -LiteralPath "$lab/state.json"){
               $state=Get-A06State
               Stop-A06Owned
            }
        }
        return
    }
    $state=Get-A06State
    $apiLive=Test-A06Child api
    $webLive=Test-A06Child web
    if($Action -in 'Start','Install' -and (!(Test-Path $hostBin) -or !(Test-Path "$web/node_modules/vite/bin/vite.js"))){throw 'A06 local binaries or Web dependencies are missing'}
    if($Action -eq 'Install' -and ($apiLive -or $webLive)){throw 'Stop this trial before repeating installation'}
    if($Action -in 'Install','Start'){
        if($Action -eq 'Start' -and $apiLive -ne $webLive){throw 'Partial instance, run Stop first'}
        if($apiLive -and $webLive){Invoke-A06LabStep Check; Confirm-A06Ready; return}
        if ($Action -eq 'Start' -and $disk.AvailableFreeSpace -lt 1GB){throw 'Reserve at least 1 GiB for the private local Host'}
        $occupied=[Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port
        if($state.api -in $occupied -or $state.grpc -in $occupied -or $state.web -in $occupied){throw 'A06 application port occupied'}
        Invoke-A06LabStep Resume
        try{
            if($Action -eq 'Install'){Invoke-A06LabStep Init; Stop-A06Owned; return}
            # Preserve prior transient records in the private ACL before the native driver updates them.
            $save=Join-Path $lab (Split-Path $run -Leaf)
            New-Item -ItemType Directory -Path $save | Out-Null
            foreach($n in 'api.pid.json','web.pid.json','web.out','web.err','validation.txt'){
                if(Test-Path -LiteralPath "$lab/$n"){Copy-Item -LiteralPath "$lab/$n" -Destination $save}
            }
            Invoke-A06LabStep Api
            Invoke-A06Command WebStart @('pwsh','-NoProfile','-File','tools/m02lab/Web.ps1','-EnableLocal')
            Confirm-A06Ready
        }catch{
            $failure=$_
            try{Stop-A06Owned}catch{Write-Warning 'Automatic stop could not be confirmed. Inspect this run before stopping anything.'}
            throw $failure
        }
    }else{
        Invoke-A06LabStep Check
        if($Action -eq 'Check'){Confirm-A06Ready}
        else{Stop-A06Owned}
    }
}finally{
    if($locked){$gate.ReleaseMutex()}
    $gate.Dispose()
}
