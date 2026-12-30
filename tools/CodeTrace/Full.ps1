# Only for a verified, standalone source export. Preserve all native Full gate checks.
param([Parameter(Mandatory)][string]$Reference)
$ErrorActionPreference='Stop'
$here=(Resolve-Path "$PSScriptRoot/../..").Path
if((Get-Location).Path -ne $here -or (Test-Path "$here/.git")){throw 'Run in standalone Source'}
if(33306 -in [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port){throw 'Gate port occupied'}
$runtime=[IO.Path]::GetFullPath("$here/../Runtime/Docker")
New-Item -ItemType Directory -Force $runtime | Out-Null
# Only the existing non-secret compose definition and the reference UUID. Never copy .env or secrets.
foreach($f in 'compose.yaml','server.uuid'){
    $source=Join-Path $Reference $f
    if($f -eq 'compose.yaml' -and (Get-Content $source -Raw) -match '(?im)^\s*(?:MYSQL_ROOT_PASSWORD|MYSQL_PASSWORD|password)\s*[:=]'){throw 'Non-public compose settings'}
    if(Test-Path "$runtime/$f"){
        if((Get-FileHash "$runtime/$f").Hash -ne (Get-FileHash $source).Hash){throw 'Reference changed'}
    }else{Copy-Item -LiteralPath $source -Destination "$runtime/$f"}
}
# Reserve an explicit free IPAM range when Docker's automatic pools are exhausted.
# Only add network settings in this export. The gate, ownership checks and test SQL are unchanged.
$file="$here/deploy/dev/isolated.yaml"
$original=[IO.File]::ReadAllBytes($file)
if([Text.Encoding]::UTF8.GetString($original) -match '(?m)^networks:'){throw 'Check IPAM configuration'}
$subnet="10.229.$(Get-Random -Minimum 75 -Maximum 240).0/28"
$ids=docker network ls -q
if($LASTEXITCODE -or $subnet -in (docker network inspect $ids --format '{{range .IPAM.Config}}{{.Subnet}}{{end}}')){throw 'Subnet in use'}
try{
    [IO.File]::AppendAllText($file,"`nnetworks:`n  default:`n    ipam:`n      config:`n        - subnet: $subnet`n")
    & pwsh -NoProfile -File tools/run-quality-gate.ps1 -Mode Full -DockerMySql -G1OfflineReference -NoRestore
    $status=$LASTEXITCODE
}finally{[IO.File]::WriteAllBytes($file,$original)}
exit $status
