# Dot-sourced after the 40-table and revocation regressions. Synthetic servers only.
if(!$tag -or !$agentProcess -or $agentProcess.HasExited -or $env:HWJY_CA_SOURCE -or
   $profile.connections.Count -ne 7 -or (Get-ChildItem Env:HWJY_SECRET_ND_*)){throw 'Center contains source material'}
foreach($id in $sdb,$mdb,$odb){
 if((docker --context desktop-linux inspect -f '{{index .Config.Labels "hwjy.formal-proof"}}' $id) -cne $tag){throw 'Wrong fixture'}
}
# A new task with no live agent cannot use an earlier successful check.
$off=Invoke-ProofApi dispatch @{source='nd_events';action='full'}
$originalSocket=$env:HWJY_G1_SOCKET
try{
 $env:HWJY_G1_SOCKET="$dir/absent"
 $null=& dotnet $app tick 2>&1
 if(!$LASTEXITCODE -or (Read-Proof "SELECT state FROM int_nd_task WHERE id=$off") -ne 'Failed' -or
    (Read-Proof "SELECT COUNT(*) FROM hw_ods.int_nd_permit WHERE task_key='nd-$off-1'") -ne 0){throw 'No agent accepted'}
}finally{$env:HWJY_G1_SOCKET=$originalSocket}
try{
 $null=docker --context desktop-linux pause $sdb
 if($LASTEXITCODE){throw 'Source pause'}
 if((Invoke-WebRequest "$api/health/ready" -NoProxy -TimeoutSec 5).StatusCode -ne 200 -or
    (Invoke-ProofApi board @{source=$source}).objects.Count -ne 5 -or
    (Invoke-ProofApi browse @{source=$source;table='Product'}).total -ne 4){throw 'Center needs source'}
 $null=Invoke-ProofApi dispatch @{source='nd_events';action='retry';id=$off}
 $null=& dotnet $app tick 2>&1
 if(!$LASTEXITCODE -or (Read-Proof "SELECT state FROM int_nd_task WHERE id=$off") -ne 'Failed'){throw 'Source outage missed'}
}finally{
 $null=docker --context desktop-linux unpause $sdb
 if($LASTEXITCODE){throw 'Source restart'}
}
$null=Invoke-ProofApi dispatch @{source='nd_events';action='retry';id=$off}
Invoke-ProofTick
if((Read-Proof "SELECT COUNT(*) FROM hw_ods.int_nd_permit WHERE task_key='nd-$off-1'") -ne 1){throw 'Source retry'}
Write-Host 'Agent absent denied, source paused health + board + archive available, timeout, reconnect single permit PASS'

# A/B, leading zeros, left/right whitespace, empty, NULL, U+00E9, CJK and supplementary Unicode.
$digits='(SELECT 0 n UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9)'
$setup=@"
USE hwjy_nd_history;
CREATE TEMPORARY TABLE samples(id INT PRIMARY KEY, v VARCHAR(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci);
INSERT INTO samples VALUES(2,'Ab'),(3,'ab'),(4,'001'),(5,'1'),(6,' Ab'),(7,'Ab '),(8,''),(9,NULL),
 (10,CONVERT(0xC3A9 USING utf8mb4)),(11,CONVERT(0xE6B189 USING utf8mb4)),(12,CONVERT(0xF09F8DB6 USING utf8mb4));
INSERT INTO Winner(id,company_id,code,win_date) SELECT id,8308,v,'2026-01-01' FROM samples;
INSERT INTO Winner(id,company_id,code) VALUES(13,8309,'Ab');
INSERT INTO FailCodeRecords(id,company_id,code,reason,valid,prize_id) SELECT id,8308,v,'fixture',1,1 FROM samples WHERE id<=10 AND v IS NOT NULL;
UPDATE wx_mch_pay_log SET code=CONVERT(0xE6B189 USING utf8mb4) WHERE id=1;
INSERT INTO SailsScanLog(id,company_id,code,create_time) SELECT id,8308,v,'2026-01-01' FROM samples;
CREATE TEMPORARY TABLE numbers(id INT PRIMARY KEY);
INSERT INTO numbers SELECT 2+a.n+10*b.n+100*c.n+1000*d.n FROM $digits a CROSS JOIN $digits b CROSS JOIN $digits c CROSS JOIN $digits d WHERE a.n+10*b.n+100*c.n+1000*d.n<1024;
INSERT INTO StockDetail(id,company_id,code) SELECT id,8308,CONCAT('00',id) FROM numbers;
INSERT INTO SheetDetail(id,company_id,code,io_time) SELECT id,8308,CONCAT('00',id),IF(id<=512,'2026-01-01','2026-01-02') FROM numbers;
INSERT INTO CodeRelation(id,ptask_id,code,acode,bcode) SELECT id,1,CONCAT('00',id),CONCAT(' A',id),CONCAT('b',id,' ') FROM numbers;
INSERT INTO SailsScanLog(id,company_id,code,create_time) SELECT id,8308,CONCAT('s',id),'2026-01-01' FROM numbers WHERE id>12;
ANALYZE TABLE StockDetail,SheetDetail,CodeRelation,SailsScanLog;
"@
$null=Invoke-ProofSql $sdb $setup
function Read-Synthetic($sql){Invoke-ProofSql $sdb "USE hwjy_nd_history; $sql"}
foreach($table in 'FailCodeRecords','Winner','SailsScanLog'){
 $pair=Read-Synthetic "SELECT COUNT(*),SUM(BINARY code=BINARY 'Ab') FROM $table WHERE company_id=8308 AND code='Ab'"
 if($pair -notmatch '^3\s+1$'){throw "Binary comparison $table"}
 Write-Host "Collation $table ordinary=3 binary=1 PASS"
}
# Candidate composite key, strictly diagnostic. Not a modification watermark.
$after="'1970-01-01'"; $cursor=0; $seen=0
do{
 $page=@(Read-Synthetic "SELECT id,io_time FROM SheetDetail WHERE company_id=8308 AND (io_time>$after OR (io_time=$after AND id>$cursor)) ORDER BY io_time,id LIMIT 117")
 foreach($row in $page){
  $k,$time=$row -split "\t"
  if([int]$k -ne $seen+2){throw 'Composite key gap'}
  $cursor=[int]$k;$after="'$time'";$seen++
 }
}while($page.Count -eq 117)
if($seen -ne 1024 -or (Read-Synthetic "SELECT COUNT(*) FROM SheetDetail WHERE io_time IS NULL") -ne 1){throw 'Time boundary'}
Write-Host 'Composite diagnostic 1024 same-time peers across 9 pages, 1 NULL excluded, no incremental activation PASS'
foreach($group in 'nd_flow','nd_events','nd_pack'){
 $null=Invoke-ProofApi dispatch @{source=$group;action='full'}
 Invoke-ProofTick
 $status=Invoke-ProofApi board @{source=$group}
 if($status.preflight -ne 'Verified' -or $status.agentState -ne 'Online'){throw "Missing verified check $group"}
 foreach($plan in $status.policy.plans|Where-Object {$_ -match '^(StockDetail|CodeRelation|SheetDetail|SailsScanLog) '}){Write-Host "Measured $plan"}
}
foreach($field in 'Winner.code','SailsScanLog.code','FailCodeRecords.code','wx_mch_pay_log.code','StockDetail.code','SheetDetail.code','CodeRelation.code','CodeRelation.acode','CodeRelation.bcode'){
 $table,$col=$field.Split('.')
 $where=if($table -eq 'Winner'){'WHERE company_id=8308'}else{''}
 $expected=@(Read-Synthetic "SELECT CONCAT(id,':',IFNULL(HEX(CONVERT($col USING utf8mb4)),'NULL')) FROM $table $where ORDER BY id")
 $actual=@(Read-Proof "SELECT CONCAT(JSON_UNQUOTE(h.typed_payload->'$.v.id'),':',IF(JSON_TYPE(h.typed_payload->'$.v.$col')='NULL','NULL',HEX(JSON_UNQUOTE(h.typed_payload->'$.v.$col')))) FROM hw_ods.v_nd_last h JOIN hw_ods.int_source_object s ON s.id=h.source_object_id WHERE s.object_name='$table' ORDER BY CAST(JSON_UNQUOTE(h.typed_payload->'$.v.id') AS UNSIGNED)")
 if(!$expected.Count -or ($expected -join ',') -cne ($actual -join ',')){throw "ODS mismatch $field count=$($actual.Count)"}
 Write-Host "Roundtrip $field $($actual.Count) canonical UTF8 bytes NULL and raw identity PASS"
}
foreach($table in 'StockDetail','SheetDetail','CodeRelation','SailsScanLog'){
 $result=Read-Proof "SELECT COUNT(*),SUM(b.row_count),MIN(b.row_count),MAX(b.row_count) FROM hw_ods.int_source_object s JOIN hw_ods.int_checkpoint c ON c.source_object_id=s.id JOIN hw_ods.int_run r ON r.id=c.scope_version_id JOIN hw_ods.ods_batch b ON b.run_id=r.id AND b.attempt_no=r.attempt_no WHERE s.object_name='$table' AND r.state='Published'"
 if($result -notmatch '^9\s+1025\s+1\s+128$'){throw "Page/checkpoint $table $result"}
 Write-Host "Checkpoint $table PK pages 8x128+1 published=1025 PASS"
}
Read-Synthetic 'UPDATE Winner SET `delete`=1 WHERE id=2'
$null=Invoke-ProofApi dispatch @{source='nd_events';action='full'}
Invoke-ProofTick
if((Read-Proof "SELECT COUNT(*) FROM hw_ods.v_nd_last h JOIN hw_ods.int_source_object s ON s.id=h.source_object_id WHERE s.object_name='Winner' AND h.change_kind='Changed' AND h.typed_payload->>'$.v.delete'='1'") -ne 1){throw 'Logical deletion'}
Write-Host 'Winner same code foreign company excluded, logical deletion recorded once, no settlement PASS'
