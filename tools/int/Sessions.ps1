#Requires -Version 7.4
param([Parameter(Mandatory)][ValidateSet('A03','A04','A05','A06')][string]$Module)
$ErrorActionPreference='Stop'
$src=(Resolve-Path "$PSScriptRoot/../..").Path
if ($PWD.Path -ne $src -or (Test-Path "$src/.git") -or $env:HWJY_FORMAL_PROFILE -or $env:DOCKER_HOST) {throw 'Standalone local Source only'}
if (!$env:NODE_PATH) {$env:NODE_PATH = "$env:USERPROFILE/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules"}
$lab=(Resolve-Path $(if ($Module -eq 'A04') {'../private'} else {'../Lab'})).Path
function Confirm-LocalBinding($record,$stamp,$port) {
    $process=Get-Process -Id $record.pid
    if ($process.StartTime.ToUniversalTime().Ticks.ToString() -ne $stamp -or
        !(Get-NetTCPConnection -State Listen -OwningProcess $record.pid -LocalAddress '127.0.0.1' -LocalPort $port)) {throw 'Port owner mismatch'}
}
$payload=@{module=$Module;accounts=@{}}
switch ($Module) {
    'A03' {
        & pwsh -NoProfile -File tools/CodeTrace/Lab.ps1 Proof
        if ($LASTEXITCODE) {throw 'A03 identity'}
        $state=Get-Content "$lab/proof.json" -Raw|ConvertFrom-Json
        if ($state.project -cnotmatch '^ct[0-9a-f]{32}$') {throw 'A03 project'}
        foreach ($kind in 'api','web') {
            $record=Get-Content "$lab/$kind.pid" -Raw|ConvertFrom-Json
            if ($record.port -ne $state.$kind) {throw 'A03 port'}
            Confirm-LocalBinding $record $record.start $record.port
            $payload[$kind]="http://127.0.0.1:$($record.port)"
        }
        foreach ($name in 'ctalpha','ctbeta') {$payload.accounts[$name]=(Get-Content "$lab/$($state.project)/$name" -Raw).Trim()}
    }
    'A04' {
        & pwsh -NoProfile -File tools/a04-lab/Lab.ps1 -Action Check
        if ($LASTEXITCODE) {throw 'A04 identity'}
        $state=Get-Content "$lab/state.json" -Raw|ConvertFrom-Json
        foreach ($kind in 'api','web') {
            $record=Get-Content "$lab/$kind.json" -Raw|ConvertFrom-Json
            if ($record.name -ne $state.name) {throw 'A04 process'}
            $port=$state.($kind+'Port')
            Confirm-LocalBinding $record $record.start $port
            $payload[$kind]="http://127.0.0.1:$port"
        }
        foreach ($name in 'maker','reviewer') {$payload.accounts[$name]=(Get-Content "$lab/$name.key" -Raw).Trim()}
    }
    'A05' {
        . "$PSScriptRoot/../a05lab/Common.ps1"
        $null=Assert-A05Process api
        $null=Assert-A05Process web
        $payload.api=$api
        $payload.web=$web
        foreach ($name in 'owner','finance') {$payload.accounts[$name]=$accounts[$name]}
    }
    'A06' {
        & pwsh -NoProfile -File tools/m02lab/Lab.ps1 Check -EnableLocal
        if ($LASTEXITCODE) {throw 'M02 identity'}
        $state=Get-Content "$lab/state.json" -Raw|ConvertFrom-Json
        . "$PSScriptRoot/../m02lab/Host.ps1"
        $null=Confirm-M02Api
        $meta=Get-Content "$lab/web.pid.json" -Raw | ConvertFrom-Json
        if ($meta.tag -ne $state.tag) {throw 'M02 web process'}
        Confirm-LocalBinding $meta $meta.ticks $state.web
        $payload.api="http://127.0.0.1:$($state.api)"
        $payload.web="http://127.0.0.1:$($state.web)"
        foreach ($name in 'owner','reviewer') {$payload.accounts[$name]=(Get-Content "$lab/$name.key" -Raw).Trim()}
    }
}
$payload|ConvertTo-Json -Depth 3 -Compress|node tools/int/sessions.cjs
if ($LASTEXITCODE) {throw "Failed $Module session test"}
