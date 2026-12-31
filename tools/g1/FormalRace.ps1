# Disposable FormalProof control instance only. The barrier is installed on
# test tables, never in an application migration or on a retained lab.
if(!$tag -or !$mdb -or (docker --context desktop-linux inspect -f '{{index .Config.Labels "hwjy.formal-proof"}}' $mdb) -cne $tag){throw 'Proof only'}
function Set-ProofOutage($role,[bool]$stop){
 if($role -notin 'g1_center','g1_govern'){throw 'Unexpected role'}
 $binding=$profile.connections | Where-Object role -eq $role
 $apiProcess.Kill($true)
 $apiProcess.WaitForExit()
 if($stop){
  $script:originalSecret=[Environment]::GetEnvironmentVariable($binding.secretRef)
  [Environment]::SetEnvironmentVariable($binding.secretRef,[guid]::NewGuid().ToString('N'))
 }else{[Environment]::SetEnvironmentVariable($binding.secretRef,$originalSecret)}
 Start-ProofApi
 $script:operator=Connect-Proof operator
 $script:reviewer=Connect-Proof reviewer
}
function New-ProofEdit([bool]$enabled){
 $board=Invoke-ProofApi board @{source=$alias}
 $edit=$board.setting
 $edit | Add-Member -NotePropertyName policy -NotePropertyValue @{revision=$board.policy.revision;enabled=$enabled;basis='PROOF-RACE'} -Force
 return $edit
}
$alias='nd_pack'
$edit=New-ProofEdit $false
$editKey=[guid]::NewGuid().ToString()
foreach($role in 'g1_center','g1_govern'){
 try{
  Set-ProofOutage $role $true
  $denied=$false
  try{$null=Invoke-ProofApi configure $edit $operator $editKey}catch{if($_.Exception.Message -match 'API configure rejected'){$denied=$true}else{throw}}
  if(!$denied -or (Read-Proof "SELECT revision FROM int_nd_policy WHERE alias_name='$alias'") -ne 1){throw 'False success'}
 }finally{Set-ProofOutage $role $false}
 $floor=Read-Proof "SELECT revision FROM hw_ods.int_nd_floor WHERE alias_name='$alias'"
 if($floor -ne $(if($role -eq 'g1_center'){1}else{2})){throw 'Wrong failure boundary'}
 Write-Host "Revoke disconnect $role no success main=1 floor=$floor PASS"
}
$blocked=Invoke-ProofApi dispatch @{source=$alias;action='full'}
$logs=@(& dotnet $app tick 2>&1)
if(!$LASTEXITCODE -or !($logs -match 'G1.Retired') -or (Read-Proof "SELECT COUNT(*) FROM hw_ods.int_run WHERE schedule_key='nd-$blocked-1'") -ne 0){throw 'Unconfirmed policy did not stop'}
$null=Invoke-ProofApi configure $edit $operator $editKey
$null=Invoke-ProofApi configure $edit $operator $editKey
if((Read-Proof "SELECT COUNT(*) FROM int_nd_policy_log WHERE alias_name='$alias' AND revision=2") -ne 1){throw 'Retry audit'}
Write-Host "Interrupted policy rejected stale worker and same request recovered once PASS"
foreach($pass in 1,2){
 $null=Invoke-ProofApi configure (New-ProofEdit $true)
 $null=Invoke-ProofApi dispatch @{source=$alias;action='full'}
 Invoke-ProofTick
 $edit=New-ProofEdit $false
 $prior=Read-Proof "SELECT scope_version_id FROM hw_ods.int_checkpoint WHERE source_object_id=1406"
 $id=Invoke-ProofApi dispatch @{source=$alias;action='full'}
 # The agent has already written its checkpoints inside the uncommitted
 # procedure. Hold it here until revocation has raised the durable floor.
 $sql=@"
USE hw_ods;
DELIMITER //
CREATE TRIGGER proof_barrier AFTER UPDATE ON int_run FOR EACH ROW
BEGIN
 DECLARE n INT DEFAULT 0;
 IF NEW.state='Published' AND NEW.id=NEW.round_id THEN
  SET @held=GET_LOCK('proof-entered',0);
  WHILE n<300 AND IS_FREE_LOCK('proof-resume')=1 DO
   DO SLEEP(0.05);
   SET n=n+1;
  END WHILE;
  DO RELEASE_LOCK('proof-entered');
  IF n>=300 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Proof timeout'; END IF;
 END IF;
END//
DELIMITER ;
"@
 Invoke-ProofSql $odb $sql
 $workerProcess=Start-Process dotnet -ArgumentList $app,'tick' -WindowStyle Hidden -PassThru -RedirectStandardOutput "$dir/race$pass.out" -RedirectStandardError "$dir/race$pass.err"
 for($i=0;$i -lt 60;$i++){
  if((Read-Proof "SELECT IS_FREE_LOCK('proof-entered')") -eq 0){break}
  if($workerProcess.HasExited){throw 'Missed SQL barrier'}
  Start-Sleep -Milliseconds 80
 }
 if($i -eq 60){throw 'Missing barrier'}
 $null=Invoke-ProofApi configure $edit
 $null=Read-Proof "SELECT GET_LOCK('proof-resume',0);DO SLEEP(0.5);"
 if(!$workerProcess.WaitForExit(25000) -or !$workerProcess.ExitCode){throw 'Publication should lose'}
 Read-Proof 'DROP TRIGGER hw_ods.proof_barrier'
 if(!(Select-String -Quiet -Path "$dir/race$pass.err" -Pattern 'G1.Retired') -or
    (Read-Proof "SELECT COUNT(*) FROM hw_ods.int_run WHERE schedule_key='nd-$id-1' AND state='Published'") -ne 0 -or
    (Read-Proof "SELECT COUNT(*) FROM hw_ods.int_run r JOIN hw_ods.int_checkpoint c ON r.id=c.scope_version_id WHERE r.round_id=$prior") -ne 6 -or
    (Read-Proof "SELECT COUNT(*) FROM std_projection_applied WHERE projector_id='$alias' AND visible=1") -ne 0 -or
    (Read-Proof "SELECT COUNT(*) FROM int_nd_task WHERE id=$id AND state='Cancelled'") -ne 1){throw 'SQL fence failed'}
 Write-Host "Commit race pass=$pass task=$id revision=$($edit.policy.revision) G1.Retired rolled back 6/6 checkpoints=$prior visible=0 PASS"
}
