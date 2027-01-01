docker cp "$($proof.id):/var/lib/mysql/ca.pem" "$state/ods/ca.pem"
if($LASTEXITCODE){throw 'ODS CA copy failed'}
$sql="CREATE DATABASE IF NOT EXISTS nd_product_ods CHARACTER SET utf8mb4 COLLATE utf8mb4_bin; USE nd_product_ods; CREATE USER IF NOT EXISTS 'g1_def'@'%' ACCOUNT LOCK; GRANT SELECT,INSERT,UPDATE,EXECUTE ON ``nd\_product\_ods``.* TO 'g1_def'@'%';"
foreach($key in 'nd_runner','nd_project','nd_center'){
    $val=[IO.File]::ReadAllText("$env:TEST_SECRETS/$key")
    $sql+="CREATE USER '$key'@'%' IDENTIFIED BY '$val' REQUIRE SSL;"
}
try {Read-Db $proof.id $sql 2>$null} catch {throw 'Initialization stopped'}
foreach($n in '001','002','004','005','006','007'){
    $path="database/mysql/experiments/collection/access/$n.ods.sql"
    $body=Get-Content -Raw $path
    $body=$body -replace '(?m)^CREATE DEFINER=(.+?) PROCEDURE','DELIMITER //`nCREATE DEFINER=$1 PROCEDURE' -replace '(?m)^END;\r?$','END//`nDELIMITER ;'
    Read-Db $proof.id ("USE nd_product_ods;`n"+$body.Replace('`n',"`n"))
    Get-FileHash $path|Select-Object Hash,Path
}
$grants=@'
USE nd_product_ods;
GRANT EXECUTE ON PROCEDURE nd_product_ods.sp_nd_schedule TO 'nd_center'@'%';
GRANT INSERT,SELECT ON nd_product_ods.int_source_object TO 'nd_center'@'%';
GRANT INSERT,SELECT ON nd_product_ods.int_checkpoint TO 'nd_center'@'%';
GRANT INSERT,SELECT ON nd_product_ods.int_nd_floor TO 'nd_center'@'%';
GRANT INSERT,SELECT,UPDATE ON nd_product_ods.int_nd_guard TO 'nd_center'@'%';
GRANT INSERT ON nd_product_ods.int_nd_permit TO 'nd_center'@'%';
GRANT EXECUTE ON PROCEDURE nd_product_ods.sp_nd_claim TO 'nd_runner'@'%';
GRANT EXECUTE ON PROCEDURE nd_product_ods.sp_nd_stage TO 'nd_runner'@'%';
GRANT EXECUTE ON PROCEDURE nd_product_ods.sp_nd_fail TO 'nd_runner'@'%';
GRANT EXECUTE ON PROCEDURE nd_product_ods.sp_nd_publish TO 'nd_runner'@'%';
GRANT EXECUTE ON PROCEDURE nd_product_ods.sp_nd_renew TO 'nd_runner'@'%';
CREATE VIEW nd_published AS SELECT r.schedule_key,r.id,r.profile,r.row_count,r.added,r.changed,r.published_at,
 r.content_digest,t.source_key,t.typed_payload,t.digest,t.observed_at,r.scope_key,r.schema_digest
 FROM int_run r JOIN ods_stage t ON t.run_id=r.id AND r.attempt_no=t.attempt_no
 JOIN ods_batch b ON b.id=t.batch_id AND b.state='Published'
 JOIN int_source_object s ON s.id=r.source_object_id AND s.object_name='Product' AND s.source_instance_id='Nanda-Product-Dev'
 WHERE r.state='Published';
GRANT SELECT ON nd_product_ods.nd_published TO 'nd_project'@'%';
GRANT SELECT,UPDATE ON nd_product_ods.int_projection_work TO 'nd_project'@'%';
'@
Read-Db $proof.id $grants
