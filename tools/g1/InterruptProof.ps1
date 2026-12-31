# Hold the second batch in a temporary database trigger while the first is committed.
if(!$tag -or !$agentProcess -or (docker --context desktop-linux inspect -f '{{index .Config.Labels "hwjy.formal-proof"}}' $odb) -cne $tag){throw 'Proof only'}
foreach($fault in 'crash','timeout','cancel'){
 $prior=(Invoke-ProofApi browse @{source=$source;table='Product'}).round
 $id=Dispatch-Proof full
 $jobKey="nd-$id-1"
 $barrier=@"
USE hw_ods;
DELIMITER //
CREATE TRIGGER hold_stage BEFORE INSERT ON ods_batch FOR EACH ROW
BEGIN
 IF (SELECT source_object_id FROM int_run WHERE id=NEW.run_id)=1402 THEN
  SET @held=GET_LOCK('ready-stage',0);
  DO SLEEP(8);
  DO RELEASE_LOCK('ready-stage');
 END IF;
END//
DELIMITER ;
"@
 Invoke-ProofSql $odb $barrier
 $workerProcess=Start-Process dotnet -ArgumentList $app,'tick' -WindowStyle Hidden -PassThru -RedirectStandardOutput "$dir/$fault.out" -RedirectStandardError "$dir/$fault.err"
 for($i=0;$i -lt 60;$i++){
  if((Invoke-ProofSql $odb "SELECT IS_FREE_LOCK('ready-stage')") -eq 0){break}
  if($workerProcess.HasExited){throw 'Stage missed'}
  Start-Sleep -Milliseconds 100
 }
 if($i -eq 60 -or (Read-Proof "SELECT COUNT(*) FROM hw_ods.ods_batch b JOIN hw_ods.int_run r ON r.id=b.run_id WHERE r.schedule_key='$jobKey' AND b.state='Staged'") -ne 1){throw 'Missing staged row'}
 $live=Invoke-ProofApi board @{source=$source}
 if($live.collector -ne 'Running' -or (Invoke-ProofApi browse @{source=$source;table='Product'}).round -ne $prior){throw 'Staging visible or lease missing'}
 if($fault -eq 'crash'){
  $agentProcess.Kill()
  $agentProcess.WaitForExit()
  $output.Result >> "$dir/agent.log"
 }elseif($fault -eq 'cancel'){$null=Dispatch-Proof cancel $id}
 if(!$workerProcess.WaitForExit(40000) -or !$workerProcess.ExitCode){throw "Expected $fault failure"}
 Invoke-ProofSql $odb 'DROP TRIGGER hw_ods.hold_stage'
 $expected=if($fault -eq 'cancel'){'Cancelled'}else{'Failed'}
 if((Read-Proof "SELECT state FROM int_nd_task WHERE id=$id") -ne $expected -or
    (Read-Proof "SELECT COUNT(*) FROM hw_ods.int_run WHERE schedule_key='$jobKey' AND state='Published'") -ne 0 -or
    (Invoke-ProofApi browse @{source=$source;table='Product'}).round -ne $prior){throw "Partial $fault"}
 if($fault -eq 'cancel'){Write-Host 'In-flight task cancelled, old projection retained PASS';continue}
 if($fault -eq 'timeout'){
  if((Get-Content "$socket.json" -Raw|ConvertFrom-Json).state -ne 'Timeout'){throw 'Timeout not recorded'}
  Stop-ProofAgent
 }
 Read-Proof "UPDATE hw_ods.int_checkpoint c JOIN hw_ods.int_run r ON c.source_object_id=r.source_object_id SET c.lease_until=UTC_TIMESTAMP()-INTERVAL 1 SECOND WHERE r.schedule_key='$jobKey' AND c.holder_id IS NOT NULL"
 $socket="$dir/$fault"
 $env:HWJY_G1_SOCKET=$socket
 $bound=if($fault -eq 'crash'){5}else{180}
 Start-ProofAgent "restart-$fault" --serve $agentCfg $bound
 $null=Dispatch-Proof retry $id
 Invoke-ProofTick
 if((Read-Proof "SELECT COUNT(*) FROM hw_ods.int_run WHERE schedule_key='$jobKey' AND state='Published' AND attempt_no=2 AND row_count=1") -ne 5 -or
    (Read-Proof "SELECT COUNT(*) FROM hw_ods.ods_batch b JOIN hw_ods.int_run r ON b.run_id=r.id WHERE r.schedule_key='$jobKey' AND b.attempt_no=1 AND b.state<>'Isolated'") -ne 0 -or
    (Read-Proof "SELECT COUNT(*) FROM int_nd_task WHERE id=$id AND state='Done'") -ne 1){throw "Retry $fault"}
 Write-Host "$fault after staging, published=0, retry same task 5/5, old attempt isolated PASS"
}
