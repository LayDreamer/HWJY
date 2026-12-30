# Requires Open-LocalStack and Set-LocalEnvironment; fail closed even if called directly.
if (!$Lab -or $stack -ne 'lab' -or $state.stack -ne 'lab' -or !$verified.ods -or !$state.source.synthetic) {
    throw 'Run Init -Lab and Demo -Lab before testing'
}
$previous=$env:HWJY_G1_INTEGRATION
$env:HWJY_G1_INTEGRATION='isolated-lab'
try {
    $label='g1-'+[DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')+'-'+[guid]::NewGuid().ToString('N')
    $expected=@(Get-Content "$PSScriptRoot/expected-tests.txt" | Sort-Object)
    function Assert-G1Cases([string[]]$Names) {
        $actual=@($Names | ForEach-Object { $_.Trim().Split('(')[0] } | Sort-Object)
        if (!$expected.Count -or $expected.Count -ne $actual.Count -or ($expected -join '|') -cne ($actual -join '|')) {
            throw 'G1 case inventory mismatch'
        }
    }
    $discovery=& dotnet test src/modules/admin/ZhonTai.Admin.Tests -c Release --no-build --no-restore --tl:off --filter 'G1=MySql|G1=Unit' --list-tests
    if ($LASTEXITCODE) { throw 'G1 discovery failed' }
    Assert-G1Cases @($discovery -match '^\s+ZhonTai\.Admin\.Tests\.G1\.')

    $trx="$homeDir/$label.trx"
    & dotnet test src/modules/admin/ZhonTai.Admin.Tests -c Release --no-build --no-restore --tl:off --filter 'G1=MySql|G1=Unit' --logger "trx;LogFileName=$label.trx" --results-directory $homeDir *> "$homeDir/$label.log"
    $rc=$LASTEXITCODE
    if (!(Test-Path -LiteralPath $trx)) { throw "Missing test report $label" }
    [xml]$doc=Get-Content -LiteralPath $trx -Raw -Encoding UTF8
    $results=@($doc.TestRun.Results.UnitTestResult)
    $counts=$doc.TestRun.ResultSummary.Counters
    if ($doc.TestRun.ResultSummary.outcome -ne 'Completed' -or $counts.total -ne $expected.Count -or
        $counts.executed -ne $expected.Count -or $counts.passed -ne $expected.Count -or
        @($results.testId | Sort-Object -Unique).Count -ne $expected.Count) { throw "Incomplete or failed G1 report $label" }
    Assert-G1Cases $results.testName
    foreach ($test in $results | Sort-Object testName) {
        $name=$test.testName.Split('(')[0]
        Write-Host "$($test.outcome) $name"
        if ($test.outcome -eq 'Passed') {
            $test.Output.StdOut -split "`n" | Where-Object { $_ -match '^(round |run |product |activity |synthetic |T\d|main |source |mapping |trace |audit )' } | ForEach-Object { Write-Host $_ }
        }
    }
    Write-Host "G1 report $label tests=$($results.Count)"
    if ($rc -or !$results.Count -or @($results | Where-Object { $_.outcome -ne 'Passed' }).Count -or
        !($results.testName -match 'LabTests\.') -or !($results.testName -match 'CoreRulesTests\.')) { throw 'G1 checks failed' }
} finally { $env:HWJY_G1_INTEGRATION=$previous }
