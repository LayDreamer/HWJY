# Local Docker exhausts automatic address pools. Supply an unused IPAM subnet only.
# Run from the independent export. Keep the native gate and proof scripts byte-identical.
$ErrorActionPreference='Stop'
if ((Test-Path .git) -or !(Test-Path ../baseline.json)) {throw 'Run only inside the task export'}
if ([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port -contains 33306) {throw '33306 busy'}
$path=(Resolve-Path deploy/dev/isolated.yaml).Path
$manifest=Get-Content ../baseline.json -Raw | ConvertFrom-Json
foreach($file in 'deploy/dev/isolated.yaml','deploy/dev/common.ps1','tools/docker-mysql.ps1','tools/run-quality-gate.ps1','tools/run-mysql-acceptance.ps1','tools/run-p0-gate.ps1'){
    if ((Get-FileHash $file).Hash -ne ($manifest.entries | Where-Object file -eq $file).sha256) {throw "Unverified gate file $file"}
}
if (!(Test-Path ../Runtime/Docker/compose.yaml) -or !(Test-Path ../Runtime/Docker/server.uuid)) {throw 'Provide offline identity reference only'}
$original=[IO.File]::ReadAllBytes($path)
$subnet="10.228.$(Get-Random -Minimum 1 -Maximum 255).0/28"
$overlay="`nnetworks:`n  default:`n    ipam:`n      config:`n        - subnet: $subnet`n"
try {
    [IO.File]::AppendAllText($path,$overlay)
    Write-Output "A04 local network $subnet"
    & pwsh -NoProfile -File tools/run-quality-gate.ps1 -Mode Full -NoRestore -DockerMySql -G1OfflineReference
    $code=$LASTEXITCODE
} finally {
    if ([IO.File]::ReadAllText($path) -cne ([Text.Encoding]::UTF8.GetString($original)+$overlay)) {throw 'Compose changed during gate'}
    [IO.File]::WriteAllBytes($path,$original)
}
exit $code
