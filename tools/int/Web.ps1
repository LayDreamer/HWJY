#Requires -Version 7.4
# Run inside one restored Source, after that module's own isolated API and Web start.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('A03','A04','A05','A06')][string]$Module,
    [switch]$Joint,
    [ValidateSet('All','Check','Browse','flow','controls','loss','read','OLD','NEW','Form')][string]$Stage = 'All'
)
$ErrorActionPreference = 'Stop'
$src = (Resolve-Path "$PSScriptRoot/../..").Path
if ($PWD.Path -ne $src -or (Test-Path "$src/.git") -or $env:HWJY_FORMAL_PROFILE -or $env:DOCKER_HOST) {
    throw 'Run only in the local standalone Source of this module'
}
if ($Joint -and $Module -ne 'A05') {throw 'Joint input belongs to A05 only'}
$stages = @{A03=@('Check','Browse');A04=@('flow','controls','loss');A05=@('OLD','NEW','Form');A06=@('Browse')}
$selected = $stages[$Module]
if ($Stage -ne 'All') {
    if ($Stage -notin $selected -and !($Stage -eq 'read' -and $Module -eq 'A04')) {throw 'Invalid module/stage pair'}
    $selected = @($Stage)
}
$runtime = "$env:USERPROFILE/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules"
if (!$env:NODE_PATH) {$env:NODE_PATH = $runtime}
if (!(Test-Path "$env:NODE_PATH/playwright-core/package.json")) {throw 'Point NODE_PATH to local playwright-core node_modules'}
if (!$env:A05_PLAYWRIGHT) {$env:A05_PLAYWRIGHT = "$env:NODE_PATH/playwright-core"}
foreach ($name in $selected) {
    Write-Output "BEGIN $Module $name"
    switch ($Module) {
        'A03' {
            & pwsh -NoProfile -File tools/CodeTrace/Lab.ps1 $name
        }
        'A04' {
            & pwsh -NoProfile -File tools/a04-lab/Test.ps1 -Mode $name
        }
        'A05' {
            $params = @()
            if ($Joint -and $name -ne 'Form') {$params += '-Joint'}
            if ($name -eq 'NEW') {$params += '-NewBatch'}
            if ($name -eq 'Form') {$params += '-FormOnly'}
            & pwsh -NoProfile -File tools/a05browser/Run.ps1 @params
        }
        'A06' {
            & pwsh -NoProfile -File tools/m02lab/Lab.ps1 Check -EnableLocal
            if ($LASTEXITCODE) {throw 'M02 lab identity failed'}
            $lab = (Resolve-Path ../Lab).Path
            $state = Get-Content "$lab/state.json" -Raw | ConvertFrom-Json
            . "$src/tools/m02lab/Host.ps1"
            $null = Confirm-M02Api
            $meta = Get-Content "$lab/web.pid.json" -Raw | ConvertFrom-Json
            $web = Get-Process -Id $meta.pid
            if ($web.ProcessName -ne 'node' -or $web.Path -ne $meta.path -or $web.StartTime.ToUniversalTime().Ticks.ToString() -ne $meta.ticks -or
                $meta.tag -ne $state.tag -or !(Get-NetTCPConnection -OwningProcess $web.Id -LocalPort $state.web -LocalAddress 127.0.0.1 -State Listen)) {
                throw 'Invalid M02 web identity'
            }
            & node tools/m02lab/browser.cjs --local
        }
    }
    if ($LASTEXITCODE) {throw "Failed $Module $name"}
    Write-Output "PASS $Module $name"
}
