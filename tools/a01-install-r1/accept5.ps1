#Requires -Version 7.4
param(
    [Parameter(Mandatory)][string]$Run,
    [ValidateSet('All','Prepare','Test','Joint','Finish','Recover')][string]$Phase='All'
)
$ErrorActionPreference='Stop'
$base=(Resolve-Path -LiteralPath $Run).Path
$cwd=(Resolve-Path -LiteralPath "$base/T5/Source").Path
if ($cwd -ne (Get-Location).Path -or $cwd -ne "$base\T5\Source" -or (Test-Path "$cwd/.git") -or
    !($base+'\').StartsWith('D:\Code\HWJY\I01\',[StringComparison]::OrdinalIgnoreCase) -or
    $env:HWJY_FORMAL_PROFILE -or $env:HWJY_G1_LOCAL -or $env:DOCKER_HOST) {throw 'Expected the isolated T5/Source of this release'}
foreach ($folder in $base,"$base/T5",$cwd) {
    if ((Get-Item -LiteralPath $folder).Attributes -band [IO.FileAttributes]::ReparsePoint) {throw 'Redirected run directory'}
}
$env:DOTNET_PROCESSOR_COUNT='3'
$env:MSBUILDDISABLENODEREUSE='1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$webRoot="$cwd/ui/zhontai.ui.admin.vue3"
$logs=New-Item -ItemType Directory "$base/T5/check-$(Get-Date -Format yyyyMMdd-HHmmss-fff)"
function Invoke-I01Step([string]$name,[string[]]$command,[string]$dir=$cwd) {
    Push-Location -LiteralPath $dir
    try {
        $start=[datetime]::UtcNow
        $binary=$command[0]
        $arguments=$command[1..($command.Count-1)]
        if ($binary -eq 'pwsh') {
            # Wait only for the control script. Its isolated Host and Vite keep their own output handles.
            $process=Start-Process -FilePath pwsh -ArgumentList $arguments -WorkingDirectory $dir -WindowStyle Hidden -PassThru -RedirectStandardOutput "$($logs.FullName)/$name.log" -RedirectStandardError "$($logs.FullName)/$name.err"
            $process.WaitForExit()
            $exit=$process.ExitCode
        } else {
            & $binary @arguments *> "$($logs.FullName)/$name.log"
            $exit=$LASTEXITCODE
        }
        [ordered]@{name=$name;start=$start;seconds=([datetime]::UtcNow-$start).TotalSeconds;exit=$exit;
            command=($command -join ' ').Replace($env:USERPROFILE,'~')} | ConvertTo-Json -Compress | Add-Content "$($logs.FullName)/steps.jsonl"
        Write-Host "$name exit=$exit"
        if ($exit) { throw "A05 $name failed" }
    } finally { Pop-Location }
}
function Invoke-I01Lab([string]$action,[string]$tag,[string]$folder=$cwd) {
    Invoke-I01Step $tag @('pwsh','-NoProfile','-File','tools/a05lab/Lab.ps1',$action) $folder
}
function Build-I01Tool([string]$folder) {
    Invoke-I01Step ToolRestore @('dotnet','restore','tools/a05lab/A05Lab.csproj','--source',"$env:USERPROFILE/.nuget/packages",'-p:NuGetAudit=false','--artifacts-path','../Lab/build') $folder
    Invoke-I01Step ToolBuild @('dotnet','build','tools/a05lab/A05Lab.csproj','-c','Release','--no-restore','--artifacts-path','../Lab/build','-m:3') $folder
}
if ($Phase -eq 'Recover') {
    $dest=(Resolve-Path -LiteralPath "$base/T5R/Source").Path
    if ($dest -ne "$base\T5R\Source" -or (Test-Path "$dest/.git") -or (Test-Path "$base/T5R/Lab/instance.json")) {throw 'Fresh separate T5R required'}
    Build-I01Tool $dest
    Invoke-I01Lab Up SourceUp
    try {
        Invoke-I01Lab Create TargetCreate $dest
        try {
            Invoke-I01Step Recover @('pwsh','-NoProfile','-File',"$PSScriptRoot/recover5.ps1")
        } finally { Invoke-I01Lab Down TargetDown $dest }
    } finally { Invoke-I01Lab Down SourceDown }
    return
}
$running=$false
try {
    if ($Phase -in 'All','Prepare') {
        Invoke-I01Step Restore @('dotnet','restore','src/modules/admin/ZhonTai.Admin.Host','--source',"$env:USERPROFILE/.nuget/packages",'-p:NuGetAudit=false')
        Invoke-I01Step Build @('dotnet','build','src/modules/admin/ZhonTai.Admin.Host','-c','Release','--no-restore','-m:3')
        Build-I01Tool $cwd
        Invoke-I01Step Install @('pnpm.cmd','install','--offline','--frozen-lockfile','--package-import-method=copy') $webRoot
        Invoke-I01Lab Create Create
        $running=$true
        Invoke-I01Lab Init Init
        Invoke-I01Lab Init Repeat
        Invoke-I01Lab Start Start
    }
    if ($Phase -in 'All','Test') {
        $state=Get-Content ../Lab/instance.json -Raw | ConvertFrom-Json
        if ($state.source -ne $cwd -or $state.tag -notmatch '^a05m08[0-9a-f]{20}$') {throw 'Foreign local state'}
        $contract="$webRoot/src/api/stocktake"
        $hashes=@(Get-FileHash -LiteralPath "$contract/Stocktake.ts","$contract/data-contracts.ts" | Select-Object -ExpandProperty Hash)
        Invoke-I01Step Client @('node','gen/gen-api.js','--stocktake','--port',$state.apiPort) $webRoot
        $regenerated=@(Get-FileHash -LiteralPath "$contract/Stocktake.ts","$contract/data-contracts.ts" | Select-Object -ExpandProperty Hash)
        if (($hashes -join '-') -ne ($regenerated -join '-')) {throw 'Generated client drift'}
        Invoke-I01Step Types @('pnpm.cmd','run','typecheck') $webRoot
        Invoke-I01Step Api2 @('pwsh','-NoProfile','-File','tools/a05verify/Accept.ps1','-Category','channel2','-Product','00017','-Month','06')
        Invoke-I01Step Api3 @('pwsh','-NoProfile','-File','tools/a05verify/Accept.ps1','-Category','channel3','-Product','00018','-Month','05')
        Invoke-I01Step Revocation @('pwsh','-NoProfile','-File','tools/a05verify/Revocation.ps1')
        Invoke-I01Step Timeout @('pwsh','-NoProfile','-File','tools/a05verify/Timeout.ps1')
    }
    if ($Phase -in 'All','Joint') {
        Invoke-I01Step Session @('pwsh','-NoProfile','-File','tools/int/Sessions.ps1','-Module','A05')
        Invoke-I01Step Read @('pwsh','-NoProfile','-File','tools/a05verify/Joint.ps1','Read')
        Invoke-I01Step Chrome @('pwsh','-NoProfile','-File','tools/int/Web.ps1','-Module','A05','-Joint')
        Invoke-I01Step Confirm @('pwsh','-NoProfile','-File','tools/a05verify/Joint.ps1','Confirm')
    }
    if ($Phase -in 'All','Finish') {
        Invoke-I01Step Audit @('pwsh','-NoProfile','-File','tools/a05verify/Audit.ps1','Before')
        Invoke-I01Step Restart @('pwsh','-NoProfile','-File','tools/a05verify/Restart.ps1')
    }
} catch {
    if ($running) {
        try { Invoke-I01Lab Stop StopOnFailure; Invoke-I01Lab Down DownOnFailure } catch { Write-Warning 'Check dedicated T5 ownership and stop state' }
    }
    throw
}

