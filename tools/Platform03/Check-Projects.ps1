# Independent suites outside P0Gate. Pipeline requires its own source and ODS.
param([Parameter(Mandatory)][string]$Results)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
Push-Location (Resolve-Path "$PSScriptRoot/../..")
try {
    $json = & python -B tools/quality/engineering.py --list-trx
    if ($LASTEXITCODE -or !$json) { throw 'Independent test discovery failed' }
    $suites = @($json | ConvertFrom-Json)
    foreach ($required in 'src/modules/company/HWJY.Marketing.Tests/HWJY.Marketing.Tests.csproj','tools/Nanda.Segments/Tests/Tests.csproj') {
        if ($required -cnotin $suites) { throw "Missing mandatory suite $required" }
    }
    foreach($suite in $suites){
        $name=[IO.Path]::GetFileNameWithoutExtension($suite)
        $report="$name-$([guid]::NewGuid().ToString('N')).trx"
        dotnet test $suite -c Release -m:1 -nodeReuse:false --results-directory $Results "--logger:trx;LogFileName=$report"
        $counts=([xml](Get-Content "$Results/$report" -Raw)).TestRun.ResultSummary.Counters
        if(!$counts -or [int]$counts.total -lt 1 -or $counts.executed -ne $counts.total -or $counts.passed -ne $counts.total){throw "$name skipped or missing results"}
    }
    $offline = dotnet run --project src/collectors/HWJY.Collector.Offline.Tests -c Release --no-launch-profile
    if ($LASTEXITCODE -or !($offline -match '^TOTAL PASS [1-9][0-9]*$')) { throw 'Missing offline test result' }
    $offline
    foreach($project in 'src/collectors/HWJY.Collector.Collect02.Tests','tools/I02.Worker','tools/Hwjy.G1','src/collectors/HWJY.Collector.Nanda.Agent'){
        dotnet build $project -c Release -m:1 -nodeReuse:false --tl:off
    }
    Write-Host 'Collect02 pipeline and worker integration require dedicated fixtures. Build only for these targets.'
} finally { Pop-Location }
