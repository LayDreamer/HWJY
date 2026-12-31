# Independent suites outside P0Gate. Pipeline requires its own source and ODS.
param([Parameter(Mandatory)][string]$Results)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
Push-Location (Resolve-Path "$PSScriptRoot/../..")
try {
    foreach($suite in 'src/modules/company/HWJY.Marketing.Tests','tools/Nanda.Segments/Tests'){
        $name=(Split-Path $suite -Leaf)
        $report="$name-$([guid]::NewGuid().ToString('N')).trx"
        dotnet test $suite -c Release -m:1 -nodeReuse:false --results-directory $Results "--logger:trx;LogFileName=$report"
        $counts=([xml](Get-Content "$Results/$report" -Raw)).TestRun.ResultSummary.Counters
        if(!$counts -or [int]$counts.total -lt 1 -or $counts.passed -ne $counts.total){throw "$name skipped or missing results"}
    }
    dotnet run --project src/collectors/HWJY.Collector.Offline.Tests -c Release --no-launch-profile
    foreach($project in 'src/collectors/HWJY.Collector.Collect02.Tests','tools/I02.Worker','tools/Hwjy.G1','src/collectors/HWJY.Collector.Nanda.Agent'){
        dotnet build $project -c Release -m:1 -nodeReuse:false --tl:off
    }
    Write-Host 'Collect02 pipeline and worker integration require dedicated fixtures. Build only for these targets.'
} finally { Pop-Location }
