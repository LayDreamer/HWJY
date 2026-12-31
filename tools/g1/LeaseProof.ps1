# All SQL clients are confined to the two ephemeral servers. No credentials on argv or in logs.
if(!$tag -or !$agentProcess -or $env:PROOF_ODS_UUID -ne $servers.ods.uuid){throw 'Proof only'}
function Start-RoleQuery($role,$statement){
 $b=$agentCfg.connections|Where-Object role -eq $role
 $id=if($b.database -eq 'hw_ods'){$odb}elseif($b.database -eq 'hwjy_nd_history'){$sdb}else{throw 'Unknown role'}
 $psi=[Diagnostics.ProcessStartInfo]::new('docker')
 $psi.CreateNoWindow=$true
 $psi.UseShellExecute=$false
 $psi.RedirectStandardInput=$psi.RedirectStandardOutput=$psi.RedirectStandardError=$true
 $psi.Environment['MYSQL_PWD']=$agentSecrets[$b.secretRef]
 foreach($arg in '--context','desktop-linux','exec','-i','-e','MYSQL_PWD',$id,'mysql','--ssl-mode=REQUIRED','-h127.0.0.1',"-u$role",'-BN',$b.database){$psi.ArgumentList.Add($arg)}
 $client=[Diagnostics.Process]::Start($psi)
 $client.StandardInput.WriteLine($statement)
 $client.StandardInput.Close()
 return $client
}
function Assert-Refused($role,$statement,$why){
 $client=Start-RoleQuery $role $statement
 if(!$client.WaitForExit(12000) -or !$client.ExitCode -or $client.StandardError.ReadToEnd() -notmatch $why){throw "Missing denial $role $why"}
}
$agentRole='g1_nd_master_agent'
Assert-Refused $agentRole 'select * from int_run limit 0' '1142'
Assert-Refused $agentRole 'update int_run set state=state where 0' '1142'
Assert-Refused $agentRole 'CREATE TABLE forbidden(i int)' '1142'
Assert-Refused $agentRole 'USE hw_main' '1044|1049'
Assert-Refused $agentRole "CALL sp_nd_schedule('nd-master','blocked',0)" '1370'
Assert-Refused g1_nd_master_read 'UPDATE Product SET id=id WHERE 0' '1142'
Assert-Refused g1_nd_master_read 'SELECT * FROM ApplyCode LIMIT 0' '1142'
Write-Host 'Source out-of-scope and writes, ODS SELECT DML DDL control procedure and cross-db denied PASS'
$leased=Dispatch-Proof full
$schedule="nd-$leased-1"
$rid=Read-Proof "CALL hw_ods.sp_nd_schedule('nd-master','$schedule',0)"
Assert-Refused g1_nd_pack_agent "CALL sp_nd_claim('$schedule','wrongAgent','wrongSnap')" 'G1.NotScheduled'
$c1=Start-RoleQuery $agentRole "CALL sp_nd_claim('$schedule','firstWorker','firstSnapshot')"
$c2=Start-RoleQuery $agentRole "CALL sp_nd_claim('$schedule','otherWorker','otherSnapshot')"
foreach($c in $c1,$c2){if(!$c.WaitForExit(10000)){throw 'Claim timeout'}}
if($c1.ExitCode+$c2.ExitCode -ne 1 -or ($c1.StandardError.ReadToEnd()+$c2.StandardError.ReadToEnd()) -notmatch 'G1.Busy'){throw 'Race'}
$old=Read-Proof "SELECT CONCAT(id,',',QUOTE(holder_id),',',fencing_token,',',attempt_no,',',QUOTE(snapshot_id)) FROM hw_ods.int_run WHERE id=$rid"
Read-Proof "UPDATE hw_ods.int_checkpoint c JOIN hw_ods.int_run r ON c.source_object_id=r.source_object_id SET c.lease_until=UTC_TIMESTAMP()-INTERVAL 1 SECOND WHERE r.round_id=$rid"
Assert-Refused $agentRole "CALL sp_nd_renew($old)" 'G1.Fenced'
Invoke-ProofTick
Assert-Refused $agentRole "CALL sp_nd_publish($old,'[]')" 'G1.Fenced'
if((Read-Proof "SELECT COUNT(*) FROM hw_ods.int_run WHERE round_id=$rid AND state='Published' AND attempt_no=2") -ne 5){throw 'Claim recovery'}
$replay=Start-RoleQuery $agentRole "CALL sp_nd_claim('$schedule','replayWorker','replaySnapshot')"
if(!$replay.WaitForExit(10000) -or $replay.ExitCode -or ([regex]::Matches($replay.StandardOutput.ReadToEnd(),'Published')).Count -ne 5){throw 'Replay'}
Write-Host 'Two concurrent claims, one Busy, wrong group denied, expiry, renew and stale publish fenced, takeover and repeat 5/5 PASS'