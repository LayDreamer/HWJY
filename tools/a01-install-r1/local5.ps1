#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Root,
    [Parameter(Mandatory)][ValidateSet('Install','Start','Check','Stop')][string]$Action
)
$ErrorActionPreference='Stop'
if (!$IsWindows -or ![IO.Path]::IsPathFullyQualified($Root)) {throw 'Absolute local Windows T5 directory required'}
$allowed='D:\Code\HWJY\I01'
$root5=(Resolve-Path -LiteralPath $Root).Path
$src5=(Resolve-Path -LiteralPath "$root5/Source").Path
if (!$root5.StartsWith("$allowed\",[StringComparison]::OrdinalIgnoreCase) -or
    (Split-Path $root5 -Leaf) -ne 'T5' -or $src5 -ne "$root5\Source" -or (Test-Path -LiteralPath "$src5/.git")) {
    throw 'Use a private T5/Source below I01'
}
for($path=$src5;$path -ne $allowed;$path=Split-Path $path) {
    if((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected T5 root'}
}
foreach($name in 'Lab','Evidence','Local'){
    $dir5="$root5/$name"
    if((Test-Path -LiteralPath $dir5) -and ((Get-Item -LiteralPath $dir5).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Redirected state directory'}
}
$manifest="$PSScriptRoot/Unified.json"
if(!(Test-Path -LiteralPath $manifest)) { $manifest="$allowed/Unified.json" }
if((Get-FileHash -LiteralPath $manifest).Hash -ne '83E69B3010E55260A964153231F08E4A0D2A4CC4FD01977DCD5E86BC31EBF55B'){ throw 'Missing or incorrect unified archive inventory' }
$hashes=Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json -AsHashtable
if($hashes.Count -ne 1734){throw 'Wrong release'}
foreach($file5 in $hashes.Keys){
    if($Action -ne 'Install' -and $file5 -notmatch '^(tools/a05lab/|database/|src/modules/admin/ZhonTai.Admin.Host/Program.cs|ui/zhontai.ui.admin.vue3/package.json)'){continue}
    $path5="$src5/$file5"
    if(((Get-Item -LiteralPath $path5).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        (Get-FileHash -LiteralPath $path5).Hash -ne $hashes[$file5]){throw "Candidate changed: $file5"}
}
if($Action -eq 'Install'){
    foreach($item in 'Lab','Evidence','Source/ui/zhontai.ui.admin.vue3/node_modules'){
        if(Test-Path -LiteralPath "$root5/$item"){throw 'Fresh export required. Use Start for an existing installation.'}
    }
} elseif(!(Test-Path -LiteralPath "$root5/Lab/credentials.dpapi") -or !(Test-Path -LiteralPath "$root5/Lab/instance.json")){
    throw 'Missing private T5 installation'
}
$local5=[IO.Directory]::CreateDirectory("$root5/Local")
$guard=[IO.File]::Open("$local5/control.lock",'OpenOrCreate','ReadWrite','None')
$log5=New-Item -ItemType Directory -Path "$local5/$Action-$(Get-Date -Format yyyyMMdd-HHmmss-fff)"
$original5=@{}
foreach($key5 in 'DOTNET_PROCESSOR_COUNT','MSBUILDDISABLENODEREUSE','DOTNET_CLI_TELEMETRY_OPTOUT'){$original5[$key5]=[Environment]::GetEnvironmentVariable($key5)}
$env:DOTNET_PROCESSOR_COUNT='3'
$env:MSBUILDDISABLENODEREUSE='1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
function Invoke-T5Offline([string]$step5,[string[]]$cmd5){
    $exe5=$cmd5[0]
    $args5=$cmd5[1..($cmd5.Count-1)]
    & $exe5 @args5 *> "$log5/$step5.log"
    if($LASTEXITCODE){throw "$step5 failed, check private Local logs"}
}
function Test-T5Services {
    Assert-A05Db
    foreach($kind5 in 'api','web'){ $null=Assert-A05Process $kind5 }
    $ready5=Invoke-WebRequest "$api/health/ready" -NoProxy -TimeoutSec 8 -MaximumRedirection 0
    $vite5=Invoke-WebRequest "$web/env.config.js" -NoProxy -TimeoutSec 8 -MaximumRedirection 0
    if($ready5.StatusCode -ne 200 -or $vite5.StatusCode -ne 200 -or !$vite5.Content.Contains($api)){throw 'Health check failed'}
    Write-A05Evidence "PASS A05 local ready WEB=$web API=$api"
}
function Confirm-T5Quiet {
    $listeners5=[Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port
    foreach($port5 in $a05.apiPort,$a05.webPort,$a05.grpcPort) {
        if($port5 -in $listeners5){throw 'T5 service port occupied. Check ownership.'}
    }
    foreach($kind5 in 'web','api') {
        $pid5="$lab/$kind5.pid.json"
        if(!(Test-Path -LiteralPath $pid5)){continue}
        $meta5=Get-Content -LiteralPath $pid5 -Raw|ConvertFrom-Json
        if($meta5.tag -ne $a05.tag -or $meta5.port -ne $a05["$($kind5)Port"]){throw 'Unrecognized PID record'}
        if(Get-Process -Id $meta5.id -ErrorAction SilentlyContinue){throw 'PID still in use. Check before retry.'}
        # Retain every prior process record, including stopped instances from other checks.
        Copy-Item -LiteralPath $pid5 -Destination "$log5/$kind5.$($meta5.started).pid.json"
    }
}
function Stop-T5Stack {
    & ./tools/a05lab/Lab.ps1 Stop
    Confirm-T5Quiet
    if((Invoke-A05Docker inspect $a05.id --format '{{.State.Running}}') -eq 'true'){
        & ./tools/a05lab/Lab.ps1 Down
    }
    if((Invoke-A05Docker inspect $a05.id --format '{{.State.Running}}') -ne 'false'){throw 'Database not stopped'}
}
Push-Location -LiteralPath $src5
try {
    . ./tools/a05lab/Database.ps1
    if($Action -eq 'Install'){
        $cache5="$env:USERPROFILE/.nuget/packages"
        Invoke-T5Offline Restore @('dotnet','restore','src/modules/admin/ZhonTai.Admin.Host','--source',$cache5,'-p:NuGetAudit=false')
        Invoke-T5Offline Build @('dotnet','build','src/modules/admin/ZhonTai.Admin.Host','-c','Release','--no-restore','-m:3')
        Invoke-T5Offline ToolRestore @('dotnet','restore','tools/a05lab/A05Lab.csproj','--source',$cache5,'-p:NuGetAudit=false','--artifacts-path','../Lab/build')
        Invoke-T5Offline ToolBuild @('dotnet','build','tools/a05lab/A05Lab.csproj','-c','Release','--no-restore','--artifacts-path','../Lab/build','-m:3')
        Push-Location -LiteralPath ./ui/zhontai.ui.admin.vue3
        try {Invoke-T5Offline Frontend @('pnpm.cmd','install','--offline','--frozen-lockfile','--package-import-method=copy')} finally { Pop-Location }
        & ./tools/a05lab/Lab.ps1 Create
        try {
            & ./tools/a05lab/Lab.ps1 Init
            & ./tools/a05lab/Lab.ps1 Verify
        } finally { & ./tools/a05lab/Lab.ps1 Down }
    } else {
        Assert-A05Ownership
        switch($Action){
            Start {
                Confirm-T5Quiet
                foreach($item5 in 'web.out','web.err','api.out','api.err','publish.log') {
                    if(Test-Path -LiteralPath "$lab/$item5"){Copy-Item -LiteralPath "$lab/$item5" -Destination $log5.FullName}
                }
                try {
                    & ./tools/a05lab/Lab.ps1 Up
                    . ./tools/a05lab/Database.ps1
                    & ./tools/a05lab/Lab.ps1 Start
                    Test-T5Services
                } catch {
                    Stop-T5Stack
                    throw
                }
            }
            Check {
                & ./tools/a05lab/Lab.ps1 Verify
                Test-T5Services
            }
            Stop {Stop-T5Stack}
        }
    }
    "PASS A05 local $Action" | Tee-Object -FilePath "$log5/result.txt"
} finally {
    Pop-Location
    foreach($key5 in $original5.Keys){[Environment]::SetEnvironmentVariable($key5,$original5[$key5])}
    $guard.Dispose()
}
