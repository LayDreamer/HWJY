# Sourced by FormalProof only. Credentials stay in process memory.
if(!$tag -or !$mdb -or !$sdb -or $env:PROOF_UUID -ne $servers.control.uuid){throw 'Use FormalProof'}
$hostDir="$dir/host"
$env:ASPNETCORE_ENVIRONMENT='Development'
$env:DOTNET_ENVIRONMENT='Development'
$env:ADMINCORE_CONFIGCENTER_PATH="$hostDir/ConfigCenter"
& dotnet publish src/modules/admin/ZhonTai.Admin.Host -c Release --no-build --no-restore -o $hostDir *> "$dir/build.log"
if($LASTEXITCODE){throw 'Proof host'}
@{
 AppConfig=@{assemblyNames=@('ZhonTai.Admin','Hwjy.G0','HWJY.Data');varifyCode=@{enable=$false}}
 JwtConfig=@{SecurityKey=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))}
} | ConvertTo-Json -Depth 6 | Set-Content "$hostDir/ConfigCenter/zzProof.Development.json" -Encoding utf8NoBOM
$api="http://127.0.0.1:$($profile.apiPort)"
if(@([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port) -contains $profile.apiPort){throw 'Busy API port'}
function Start-ProofApi {
 $script:apiProcess=Start-Process dotnet -ArgumentList 'ZhonTai.Admin.Host.dll' -WorkingDirectory $hostDir -WindowStyle Hidden -PassThru -RedirectStandardOutput "$dir/api.out" -RedirectStandardError "$dir/api.err"
 for($i=0;$i -lt 65;$i++){
  if($apiProcess.HasExited){throw 'API exit'}
  try{if((Invoke-WebRequest "$api/health/ready" -NoProxy -TimeoutSec 3).StatusCode -eq 200){return}}catch{}
  Start-Sleep -Milliseconds 600
 }
 throw 'API timeout'
}
function Connect-Proof($user){
 $body=@{userName=$user;password=$accounts[$user];accountType=1} | ConvertTo-Json
 $result=Invoke-RestMethod "$api/api/admin/auth/login" -Method Post -ContentType application/json -Body $body -NoProxy
 if(!$result.data.accessToken){throw "Login $user rejected $($result.code)"}
 return "Bearer "+$result.data.accessToken
}
function Invoke-ProofApi($action,$data,$auth=$operator,$request=[guid]::NewGuid().ToString()){
 $r=Invoke-RestMethod "$api/api/admin/nanda/$action" -Method Post -Body ($data | ConvertTo-Json -Depth 10) -ContentType application/json -Headers @{Authorization=$auth;'Idempotency-Key'=$request} -NoProxy -SkipHttpErrorCheck
 if(!$r.success){throw "API $action rejected $($r.code)"}
 return $r.data
}
function Invoke-ProofTick {
 & dotnet $app tick
 if($LASTEXITCODE){throw 'Task failed'}
}
function Read-Proof($sql){Invoke-ProofSql $mdb "USE hw_main; $sql"}
Start-ProofApi
$operator=Connect-Proof operator
$reviewer=Connect-Proof reviewer
Write-Host "Configured Host login two duties PASS"
foreach($s in $profile.sources){
 $key=[guid]::NewGuid().ToString()
 $inputTask=@{source=$s.alias;action='full'}
 $job=Invoke-ProofApi dispatch $inputTask $operator $key
 if($job -ne (Invoke-ProofApi dispatch $inputTask $operator $key)){throw 'Duplicate dispatch'}
}
if((Read-Proof 'SELECT COUNT(*) FROM int_nd_task WHERE state="Queued"') -ne 6){throw 'Queue'}
$apiProcess.Kill($true)
$apiProcess.WaitForExit()
Start-ProofApi
$operator=Connect-Proof operator
$reviewer=Connect-Proof reviewer
# Interrupt after the durable claim, before scheduling on ODS. Only on the
# randomly labelled disposable server. Expire the heartbeat explicitly.
if((docker --context desktop-linux inspect -f '{{index .Config.Labels "hwjy.formal-proof"}}' $mdb) -cne $tag){throw 'Proof only'}
Invoke-ProofSql $mdb @"
USE hw_ods;
DELIMITER //
CREATE TRIGGER proof_claim BEFORE INSERT ON int_nd_floor FOR EACH ROW
BEGIN
 DECLARE n INT DEFAULT 0;
 SET @held=GET_LOCK('proof-claim',0);
 WHILE n<300 AND IS_FREE_LOCK('proof-exit')=1 DO
  DO SLEEP(0.05);
  SET n=n+1;
 END WHILE;
 DO RELEASE_LOCK('proof-claim');
 SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Proof interruption';
END//
DELIMITER ;
"@
$workerProcess=Start-Process dotnet -ArgumentList $app,'--worker' -WindowStyle Hidden -PassThru -RedirectStandardOutput "$dir/claim.out" -RedirectStandardError "$dir/claim.err"
for($i=0;$i -lt 60;$i++){
 if((Read-Proof "SELECT IS_FREE_LOCK('proof-claim')") -eq 0){break}
 if($workerProcess.HasExited){throw 'Worker exited before claim'}
 Start-Sleep -Milliseconds 100
}
$claimed=Read-Proof "SELECT id FROM int_nd_task WHERE state='Running' AND fence=1"
if($i -eq 60 -or !$claimed){throw 'No durable claim'}
$workerProcess.Kill($true)
$workerProcess.WaitForExit()
$null=Read-Proof "SELECT GET_LOCK('proof-exit',0);DO SLEEP(0.5)"
Read-Proof "DROP TRIGGER hw_ods.proof_claim; UPDATE int_nd_task SET heartbeat=UTC_TIMESTAMP(6)-INTERVAL 100 SECOND WHERE id=$claimed AND state='Running' AND fence=1"
$workerProcess=Start-Process dotnet -ArgumentList $app,'--worker' -WindowStyle Hidden -PassThru -RedirectStandardOutput "$dir/worker.out" -RedirectStandardError "$dir/worker.err"
for($i=0;$i -lt 150;$i++){
 if($workerProcess.HasExited -or (Read-Proof "SELECT COUNT(*) FROM int_nd_task WHERE state='Failed'") -ne 0){throw 'Worker failed'}
 if((Read-Proof "SELECT COUNT(*) FROM int_nd_task WHERE state='Done'") -eq 6){break}
 Start-Sleep -Seconds 1
}
if($i -eq 150){throw 'Worker timeout'}
& dotnet $app health
if($LASTEXITCODE){throw 'Health'}
$workerProcess.Kill($true)
$workerProcess.WaitForExit()
if((Read-Proof "SELECT COUNT(*) FROM int_nd_task t JOIN hw_ods.int_nd_permit p ON p.round_id=t.run_id AND p.task_fence=t.fence WHERE t.id=$claimed AND t.fence=2 AND t.state='Done'") -ne 1){throw 'Takeover fence'}
Write-Host "API restart durable queue and --worker 6/6 PASS"
Write-Host "Forced worker exit task=$claimed after claim, simulated expiry, restart fence=2 single permit PASS"
$total=0
$rawCounts=@{}
$sourceSql=foreach($s in $profile.sources){
 foreach($t in $s.objects.Keys){
  $where=if($s.roster.ContainsKey($t)){" WHERE id IN ($($s.roster[$t] -join ','))"}else{''}
  "SELECT '$t',COUNT(*) FROM hwjy_nd_history.``$t``$where;"
 }
}
foreach($row in (Invoke-ProofSql $sdb ($sourceSql -join ' '))){
 $table,$num=$row -split "\s+"
 $rawCounts[$table]=[int]$num
}
foreach($s in $profile.sources){
 $board=Invoke-ProofApi board @{source=$s.alias}
 if($board.objects.Count -ne $s.objects.Count){throw 'Group mismatch'}
 foreach($o in $board.objects){
  $page=Invoke-ProofApi browse @{source=$s.alias;table=$o.table}
  $count=$rawCounts[$o.table]
  if(!$count -or $count -ne $o.staged -or $count -ne $o.rows -or $count -ne $page.total -or $page.round -ne $o.round){throw "Mismatch $($o.table)"}
  Write-Host "COUNT $($s.alias) $($o.table) $count $($o.staged) $($o.rows) $($page.total) 0 $($page.round)"
  $total++
 }
 $null=Invoke-ProofApi dispatch @{source=$s.alias;action='full'}
}
if($total -ne 40 -or (Read-Proof 'SELECT COUNT(*) FROM dq_issue') -lt 1){throw 'Facts/issues'}
foreach($i in 1..6){Invoke-ProofTick}
if((Read-Proof "SELECT COUNT(*) FROM hw_ods.int_run WHERE publish_seq=2 AND state='Published' AND added+changed+absent=0") -ne 40 -or
 (Read-Proof "SELECT COUNT(*) FROM hw_ods.ods_observation WHERE publish_seq=2") -ne 0){throw 'Repeat'}
Write-Host 'Repeat 40 logical, zero additional observations PASS'
$master=$profile.sources | Where-Object group -eq master
$source=$master.alias
$job=Invoke-ProofApi backfill @{source=$source;action='backfill';range=@{table='Product';first='1';last='1'}}
Invoke-ProofTick
$round=(Invoke-ProofApi browse @{source=$source;table='Product'}).round
if((Read-Proof "SELECT COUNT(*) FROM int_nd_task WHERE id=$job AND run_id=$round AND state='Done'") -ne 1){throw 'Range'}
$mapping=@{source=$source;table='Product';id='1';basis='PROOF';target=$profile.targetPrefix+'ITEM';round=$round}
$mapping.application=Invoke-ProofApi maintain $mapping
$null=Invoke-ProofApi approve $mapping $reviewer
$inputRebuild=@{source=$source;table='Product';round=$round}
$preview=Invoke-ProofApi preview $inputRebuild
$inputRebuild.mapping=$preview.mapping
$inputRebuild.preview=$preview.digest
$null=Invoke-ProofApi rebuild $inputRebuild
$page=Invoke-ProofApi browse @{source=$source;table='Product'}
if($page.items[0].rebuiltTarget -ne $mapping.target -or (Read-Proof "SELECT COUNT(*) FROM mdm_nd_link WHERE creator<>reviewer AND valid_from IS NOT NULL") -ne 1){throw 'Map/rebuild'}
Write-Host "Range, mapping by distinct actors, rebuild and API read round=$round PASS"
if((Read-Proof "SELECT COUNT(*) FROM hw_ods.int_projection_work w JOIN std_projection_applied a ON a.scope_version_id=w.scope_version_id AND BINARY a.projector_id=BINARY w.projector_id AND a.projector_version=w.projector_version AND a.mapping_version=w.mapping_version AND BINARY a.subject_key=BINARY w.subject_key AND a.inputs=w.inputs WHERE w.state='Done' AND a.visible=1") -ne 13){throw 'Confirmation'}
Write-Host "Five keys and inputs 13/13 PASS"
. "$PSScriptRoot/FormalRace.ps1"
$null=Invoke-ProofApi configure (New-ProofEdit $true)
$null=Invoke-ProofApi dispatch @{source=$alias;action='full'}
Invoke-ProofTick
function Confirm-ProofRejection($name,$pattern){
 $lines=@(& dotnet $app preflight 2>&1)
 $codes=[regex]::Matches(($lines -join ' '),'G1\.[A-Za-z.]+|MySQL [0-9]+').Value -join ','
 if(!$LASTEXITCODE -or !($lines -match $pattern)){throw "Unexpected $name $codes"}
 Write-Host "Rejected $name code=$codes PASS"
}
function Save-ProofProfile {
 $profile | ConvertTo-Json -Depth 15 -Compress | Set-Content $env:HWJY_FORMAL_PROFILE -Encoding utf8NoBOM
 $env:HWJY_PROFILE_SHA256=(Get-FileHash $env:HWJY_FORMAL_PROFILE).Hash.ToLowerInvariant()
}
$profile.enabled=$false
Save-ProofProfile
Confirm-ProofRejection disabled G1.Configuration
$profile.enabled=$true
$wrong=[guid]::NewGuid().ToString()
foreach($b in $profile.connections | Where-Object database -eq hwjy_nd_history){$b.serverId=$wrong}
Save-ProofProfile
Confirm-ProofRejection UUID G1.Identity
foreach($b in $profile.connections | Where-Object database -eq hwjy_nd_history){$b.serverId=$servers.source.uuid}
Save-ProofProfile
Read-Proof "UPDATE int_nd_policy SET company_id=company_id+1 WHERE alias_name='$source'"
Confirm-ProofRejection enterprise G1.Scope
Read-Proof "UPDATE int_nd_policy SET company_id=company_id-1 WHERE alias_name='$source'"
$revoke=@($master.objects.Keys | ForEach-Object {"REVOKE SELECT ON hwjy_nd_history.$_ FROM 'g1_nd_master_read'@'%';"})
Invoke-ProofSql $sdb ($revoke -join ' ')
# No schema rights: reject at connection selection. Then retain only SHOW
# VIEW on the disposable schema to exercise the separate SELECT-only guard.
Confirm-ProofRejection missing-select 'MySQL 1044'
Invoke-ProofSql $sdb "GRANT SHOW VIEW ON hwjy_nd_history.* TO 'g1_nd_master_read'@'%';"
Confirm-ProofRejection permission G1.ReadOnly
Invoke-ProofSql $sdb "REVOKE SHOW VIEW ON hwjy_nd_history.* FROM 'g1_nd_master_read'@'%';"
Invoke-ProofSql $sdb (($revoke -join ' ').Replace('REVOKE','GRANT').Replace(' FROM ',' TO '))
function Confirm-GroupFailure($case,$reason){
 $id=Invoke-ProofApi dispatch @{source=$source;action='full'}
 $log=@(& dotnet $app tick 2>&1)
 if(!$LASTEXITCODE -or !($log -match $reason)){
  $codes=[regex]::Matches(($log -join ' '),'G1\.[A-Za-z.]+|MySQL [0-9]+').Value -join ','
  throw "Unexpected failure $case $codes"
 }
 $partial=Read-Proof "SELECT COUNT(*) FROM hw_ods.ods_batch b JOIN hw_ods.int_run r ON b.run_id=r.id WHERE r.schedule_key='nd-$id-1' AND b.state='Isolated'"
 if(!$partial -or [int]$partial -lt 1 -or
 (Read-Proof "SELECT COUNT(*) FROM hw_ods.int_run WHERE schedule_key='nd-$id-1' AND state='Published'") -ne 0 -or
 (Read-Proof "SELECT COUNT(*) FROM int_nd_task WHERE id=$id AND state='Failed'") -ne 1 -or
 (Read-Proof "SELECT COUNT(*) FROM hw_ods.int_checkpoint c JOIN hw_ods.int_run r ON r.id=c.scope_version_id WHERE r.round_id=$round") -ne 5 -or
 (Invoke-ProofApi browse @{source=$source;table='Product'}).round -ne $round){throw "Partial $case"}
 Write-Host "Group failure $case staged=$partial published=0 original checkpoints=5 PASS"
}
Invoke-ProofSql $sdb 'ALTER TABLE hwjy_nd_history.DCatgory MODIFY company_id BIGINT NULL'
Confirm-ProofRejection columns G1.Schema.DCatgory
Confirm-GroupFailure schema G1.Schema.DCatgory
Invoke-ProofSql $sdb 'ALTER TABLE hwjy_nd_history.DCatgory MODIFY company_id int(11) NULL'
$digits='(SELECT 0 n UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9)'
$null=Invoke-ProofSql $sdb "USE hwjy_nd_history; INSERT INTO Distributer(id,company_id,``delete``)
 SELECT n,8308,0 FROM (SELECT 2+a.n+10*b.n+100*c.n+1000*d.n+10000*e.n n FROM $digits a CROSS JOIN $digits b CROSS JOIN $digits c CROSS JOIN $digits d CROSS JOIN $digits e) x WHERE n<=50000; ANALYZE TABLE Distributer;"
Confirm-ProofRejection budget G1.PlanBudget.Distributer
Confirm-GroupFailure plan G1.PlanBudget.Distributer
