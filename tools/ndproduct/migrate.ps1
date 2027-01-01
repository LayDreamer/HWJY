param([switch]$Rehearse,[switch]$ResumeG2,[switch]$V210)
. ./deploy/dev/common.ps1
$state=(Resolve-Path ../Runtime/Product/Stack).Path
$p=Get-Content "$state/.pub01/identity.json"|ConvertFrom-Json
$proof=(docker inspect $p.id|ConvertFrom-Json)[0]
if($proof.Id -ne $p.id -or $proof.Config.Labels.'com.docker.compose.project.working_dir' -ne "$state\deploy\dev" -or
   $proof.NetworkSettings.Ports.'33307/tcp'[0].HostIp -ne '127.0.0.1' -or
   (Read-Db $p.id 'select @@server_uuid') -ne $p.serverUuid){throw 'Wrong local target'}
function Invoke-LocalMigration([string]$file,[string]$expected){
    $file = switch -CaseSensitive ($file) {
        'g2/messages.sql' { 'experiments/messaging/messages.sql' }
        default { $_ -creplace '^nd-product/', 'experiments/product/adoption/' }
    }
    $path="database/mysql/$file"
    if((Get-FileHash $path).Hash -ne $expected){throw 'Migration changed'}
    $sql=Get-Content -Raw $path -Encoding utf8
    if($file.EndsWith('.down.sql')){$sql="DELIMITER //`n"+$sql.Replace('END;', "END//`nDELIMITER ;")}
    Read-Db $p.id ("USE admincore_host;`n"+$sql)
    Write-Host "$file $expected"
}
if($V210){
 $v=Get-Content database/mysql/experiments/product/adoption/v210.json|ConvertFrom-Json
 Invoke-LocalMigration $v.path $v.checksum
 if($Rehearse){
  Invoke-LocalMigration $v.rollbackPath $v.rollbackChecksum
  Invoke-LocalMigration $v.path $v.checksum
 }
 Invoke-LocalMigration $v.check $v.checksumCheck
 return
}
$history=Get-Content database/mysql/experiments/product/adoption/manifest.json|ConvertFrom-Json
if((Read-Db $p.id 'SELECT count(*) FROM admincore_host.pub_catalog_item') -ne '0' -or
 (Read-Db $p.id "SELECT count(*) FROM information_schema.tables WHERE table_schema='admincore_host' AND table_name IN ('mdm_nd_run','mdm_nd_history','mdm_nd_mapping')") -ne '0'){throw 'Require pristine PUB-01'}
$g2=(Get-Content database/mysql/g2-main.json|ConvertFrom-Json).migrations[-1]
if ($ResumeG2) {
    if ((Read-Db $p.id 'SELECT (SELECT count(*) FROM admincore_host.pub_outbox)+(SELECT count(*) FROM admincore_host.pub_inbox)') -ne '0'){throw 'Unexpected G2 data'}
} else {Invoke-LocalMigration $g2.path $g2.checksum}
Invoke-LocalMigration $history.path $history.checksum
if($Rehearse){
    Invoke-LocalMigration $history.rollbackPath $history.rollbackChecksum
    Invoke-LocalMigration $history.path $history.checksum
}
Invoke-LocalMigration $history.check $history.checksumCheck
