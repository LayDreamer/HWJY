if (!$env:HWJY_ND_TASK_ROOT -or !(Test-Path -LiteralPath $env:HWJY_ND_TASK_ROOT -PathType Container)) {throw 'Dedicated task root required'}
# Run from the isolated Source. Persistent, independent of PUB and the demo.
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
. ./deploy/dev/common.ps1
$state=Resolve-Path ../Runtime/Product
if (Test-Path "$state/ods.json") {
$env:TEST_PORT="33327"
$env:TEST_SECRETS="$state/ods"
$proof=Get-Content "$state/ods.json"|ConvertFrom-Json
$current=Get-DbProof hwjyndproduct01ods db 33327 hwjyndproduct01ods_data
if ($proof.id -ne $current.id -or $proof.serverUuid -ne $current.serverUuid -or (Read-Db $proof.id "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='nd_product_ods'") -ne "0"){throw "Wrong instance or already migrated"}
} else {
if ($root -ne ([IO.Path]::GetFullPath((Join-Path $env:HWJY_ND_TASK_ROOT 'Source'))) -or (Test-Path "$state/ods.json")) {throw 'Use existing installation'}
$env:TEST_PORT='33327'
$env:TEST_SECRETS="$state/ods"
New-Item -ItemType Directory $env:TEST_SECRETS|Out-Null
foreach($key in 'mysql_root','nd_runner','nd_project','nd_center'){New-LocalKey $env:TEST_SECRETS $key}
$project='hwjyndproduct01ods'
if (docker ps -aq --filter "label=com.docker.compose.project=$project") {throw 'Already provisioned'}
if ((docker volume ls -q) -contains "${project}_data") {throw 'Existing volume'}
docker compose -p $project -f deploy/dev/isolated.yaml up -d --wait db
$proof=Get-DbProof $project db 33327 "${project}_data"
$proof |ConvertTo-Json|Set-Content "$state/ods.json"
if ((Read-Db $proof.id 'show databases') -join ',' -ne 'information_schema,mysql,performance_schema,sys'){throw 'Not empty'}
}
. ./tools/ndproduct/ods-schema.ps1
