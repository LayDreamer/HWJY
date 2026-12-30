#Requires -Version 7.4
param([switch]$NewBatch,[switch]$FormOnly,[switch]$Joint)
# Run from this isolated Source. No credentials are written to command-line arguments or evidence.
. "$PSScriptRoot/../a05lab/Common.ps1"
$null=Assert-A05Process api
$null=Assert-A05Process web
$payload=@{api=$api;web=$web;accounts=@{};newBatch=[bool]$NewBatch;formOnly=[bool]$FormOnly}
if ($Joint) {
    if ($FormOnly) {throw 'Joint input requires a report'}
    $payload.joint = Get-Content -LiteralPath "$evidence/joint-read.json" -Raw | ConvertFrom-Json
    if (@($payload.joint).Count -ne 2) {throw 'Require both verified joint profiles'}
}
foreach ($role in 'owner','finance','region') {
    if (!$accounts[$role]) {throw 'Missing isolated browser identity'}
    $payload.accounts[$role]=$accounts[$role]
}
$payload | ConvertTo-Json -Depth 3 -Compress | node "$PSScriptRoot/stocktake.mjs"
if ($LASTEXITCODE) {throw 'A05 browser checks failed. See web-browser.json for the redacted stage.'}

