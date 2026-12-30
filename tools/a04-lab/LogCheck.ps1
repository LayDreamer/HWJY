# Standalone local inspection. Outputs counts only, never the matching values.
# Run after StopHost and before the next Start, which rotates the console captures.
#requires -Version 7.4
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath("$PSScriptRoot/../../..")
$lab="$root/private"
if (!(Test-Path "$root/baseline.json") -or !(Test-Path "$lab/state.json")) { throw 'A04 export required' }
$files=@(Get-ChildItem "$lab/logs/admin" -File -Filter '*.log') + @(Get-Item "$lab/api.out","$lab/api.err")
$keys=@(Get-ChildItem "$lab/*.key" | ForEach-Object { [IO.File]::ReadAllText($_.FullName).Trim() })
if ($keys.Count -lt 10 -or $files.Count -lt 3) {throw 'Missing inspection inputs'}
$keysFound=0
$inputFound=0
foreach ($file in $files) {
    if ($file.Length -eq 0) {continue}
    $text=Get-Content -Raw -Encoding utf8 -LiteralPath $file.FullName
    foreach ($key in $keys) {
        if ($text.Contains($key)) {$keysFound++}
    }
    $inputFound+=[regex]::Matches($text,'(?i)(Bearer [A-Za-z0-9_.-]{20,}|password\s*=|idempotency-key|ConnectionString\s*[:=]|TEST-REF-\d+|OLD-01|NEW-01|SYN-CO-0[12]|accessToken\s*[:=]|SYN-A|SYN-B)').Count
}
$report="$(Get-Date -AsUTC -Format o) console / NLog files=$($files.Count) keyMatches=$keysFound sampleOrSensitiveMarkers=$inputFound"
Add-Content -Encoding utf8NoBOM -LiteralPath "$root/evidence/lab/log-checks.txt" -Value $report
Write-Output $report
if ($keysFound -or $inputFound) {throw 'Restrict logs and inspect locally'}
