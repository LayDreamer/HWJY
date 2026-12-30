# Called from Sandbox.ps1 only. Each phase rechecks the target in a clean process.
if (!$EnableLocalMock -or !$r1 -or $Action -ne 'Accept') { throw 'Use Sandbox.ps1 -Action Accept -EnableLocalMock' }
$ErrorActionPreference='Stop'
$stamp=(Get-Date -Format yyyyMMdd-HHmmss)+'-'+[guid]::NewGuid().ToString('N').Substring(0,6)
$report=[IO.Directory]::CreateDirectory("$runtime/accept-$stamp").FullName
function Save-InputManifest([string]$Path) {
    $safe='safe.directory='+($PWD.Path.Replace('\','/'))
    $paths=@(& git -c $safe -c core.quotepath=false diff HEAD --name-only)
    if($LASTEXITCODE) {throw 'Git diff failed'}
    $paths+=@(& git -c $safe -c core.quotepath=false ls-files --others --exclude-standard)
    if($LASTEXITCODE) {throw 'Git ls-files failed'}
    $paths | Sort-Object -Unique -CaseSensitive | ForEach-Object {
        (Get-FileHash -LiteralPath $_).Hash.ToLowerInvariant()+'  '+$_
    } | Set-Content $Path -Encoding utf8NoBOM
}
Write-Host "Acceptance $report"
Save-InputManifest "$report/before.sha256"
& pwsh -NoProfile -File tools/g1/Run.ps1 -Action Check -Lab -EnableLocalMock *> "$report/preflight.log"
if($LASTEXITCODE) {throw 'Preflight failed'}
$steps=@()
if(Test-Path $stateFile){$steps+='Quiesce'}
$steps+=@('Init','History','Recovery','Test','Policy','Capacity','Related','Interrupt','Browser','Gate','Verify')
foreach ($step in $steps) {
    Write-Host "$(Get-Date -Format o) BEGIN $step"
    & pwsh -NoProfile -File "$PSScriptRoot/Sandbox.ps1" -Action $step -EnableLocalMock -Capacity $Capacity *> "$report/$step.log"
    if ($LASTEXITCODE) {throw "Failed $step, review $report/$step.log"}
    Write-Host "$(Get-Date -Format o) PASS $step"
}
Save-InputManifest "$report/tested.sha256"
if ((Get-FileHash "$report/before.sha256").Hash -ne (Get-FileHash "$report/tested.sha256").Hash) {throw 'Tested inputs changed'}
$results=@(Get-ChildItem artifacts/quality/p0-Full-*.trx | Sort-Object LastWriteTime -Descending | Select-Object -First 1)
foreach($pattern in 'g1-*.trx','sandbox-*.trx') {
    $results+=@(Get-ChildItem "$homeDir/$pattern" | Sort-Object LastWriteTime -Descending | Select-Object -First 1)
}
if ($results.Count -ne 3) {throw 'Missing test set'}
$names=@()
foreach ($trx in $results) {
    [xml]$xml=Get-Content $trx.FullName -Raw
    $cases=@($xml.TestRun.Results.UnitTestResult)
    if(!$cases.Count -or @($cases | Where-Object outcome -ne 'Passed').Count) {throw 'Incomplete run'}
    $names+=$cases.testName
    Copy-Item -LiteralPath $trx.FullName -Destination $report
}
$names | Sort-Object -CaseSensitive -Unique | Set-Content "$report/cases.txt"
Copy-Item artifacts/quality/frontend-*.log $report
@(Get-ChildItem $report -File) | ForEach-Object { (Get-FileHash $_).Hash+'  '+$_.Name } | Set-Content "$report/summary.sha256"
Write-Host "Accept PASS backend unique=$( @(Get-Content "$report/cases.txt").Count ) evidence=$report"
