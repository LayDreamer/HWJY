#Requires -Version 7.4
param([Parameter(Mandatory, Position=0)][ValidateSet('Create','Init','Verify','RejectRollback','Start','Stop','Down','Up','Build')][string]$Action,[switch]$ApiOnly)
. "$PSScriptRoot/Database.ps1"

function Build-A05Tool {
    dotnet build tools/a05lab/A05Lab.csproj -c Release --artifacts-path "$lab/build" > "$lab/tool-build.log"
    if ($LASTEXITCODE) {throw 'A05 build failed'}
}
function Invoke-A05Migration([string]$Mode) {
    Assert-A05Db
    $exe="$lab/build/bin/A05Lab/release/A05Lab.dll"
    if (!(Test-Path $exe)) {Build-A05Tool}
    $stdin=$accounts.Clone()
    foreach ($key in 'admin','app','migrate','log') { $stdin[$key]=$secrets[$key] }
    $previous=$env:HWJY_A05_LAB
    try {
        $env:HWJY_A05_LAB='stocktake-v1'
        $result=$stdin | ConvertTo-Json -Compress | dotnet $exe $Mode $a05.uuid $a05.dbPort
        $ok=$LASTEXITCODE -eq 0
        foreach ($line in $result) { Write-A05Evidence "$Mode $line" }
        if (!$ok) {throw "A05 $Mode failed"}
    } finally {$env:HWJY_A05_LAB=$previous}
}
switch ($Action) {
    Create {New-A05Database}
    Build {Build-A05Tool}
    Init {
        Assert-A05Db
        $fresh=(Invoke-A05Local "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='admincore_host'") -eq '0'
        Invoke-A05Migration Init
        if ($fresh) {Grant-A05Runtime}
        Invoke-A05Migration Verify
    }
    Verify {Invoke-A05Migration Verify}
    RejectRollback {
        Assert-A05Quiescent
        Invoke-A05Migration RejectRollback
    }
    Start {
        Invoke-A05Migration Verify
        . "$PSScriptRoot/Serve.ps1"
        Start-A05Services
    }
    Stop {
        . "$PSScriptRoot/Serve.ps1"
        Stop-A05Services
    }
    Down {Stop-A05Database}
    Up {
        Assert-A05Ownership
        if ((Invoke-A05Docker inspect $a05.id --format '{{.State.Running}}') -eq 'false') {
            Invoke-A05Docker start $a05.id | Out-Null
        }
        Wait-A05Database
        Invoke-A05Migration Verify
    }
}


