if(!$AgentDirectory -or !$tag -or !$agentProcess -or $agentProcess.HasExited -or
 (docker --context desktop-linux inspect -f '{{index .Config.Labels "hwjy.formal-proof"}}' $odb) -cne $tag){throw 'Proof only'}
$board=Invoke-ProofApi board @{source=$source}
if(!$board.lastActivity -or !$board.runs.items[0].recentBatches -or !$board.policy.audit){throw 'Board activity'}
Write-Host 'Board activity, command audit and batch detail PASS'
function Dispatch-Proof($action,$id=$null,$seconds=0){
 Invoke-ProofApi dispatch @{source=$source;action=$action;id=$id;seconds=$seconds}
}
$period=Dispatch-Proof periodic $null 600
if($period -ne (Dispatch-Proof periodic $null 600)){throw 'Duplicate periodic'}
$null=Dispatch-Proof pause $period
if((Read-Proof "SELECT state FROM int_nd_task WHERE id=$period") -ne 'Paused'){throw 'Pause'}
$null=Dispatch-Proof resume $period
Invoke-ProofTick
if((Read-Proof "SELECT COUNT(*) FROM int_nd_task WHERE id=$period AND cycle=2 AND state='Queued' AND due_at>UTC_TIMESTAMP()") -ne 1){throw 'Next cycle'}
$null=Dispatch-Proof cancel $period
if((Read-Proof "SELECT state FROM int_nd_task WHERE id=$period") -ne 'Cancelled'){throw 'Cancel'}
Write-Host 'Periodic duplicate, pause resume, cycle and cancel PASS'
foreach($negative in @(@('board','nonexistent',$operator),@('dispatch',$source,$reviewer))){
 $reply=Invoke-RestMethod "$api/api/admin/nanda/$($negative[0])" -Method Post -ContentType application/json -Body (@{source=$negative[1];action='full'}|ConvertTo-Json) -Headers @{Authorization=$negative[2];'Idempotency-Key'=[guid]::NewGuid().ToString()} -NoProxy -SkipHttpErrorCheck -StatusCodeVariable status
 if($status -ne 403 -or $reply.success -or $reply.code -notin 'G1.Scope','P0.Forbidden'){throw "Authorization $status $($reply.code)"}
}
Write-Host 'Unknown source and wrong duty API 403 PASS'
if($Browser){try{. "$PSScriptRoot/BrowserProof.ps1"}catch{$browserFailed=$true;Write-Warning 'Browser failure, independent checks continue'}}
. "$PSScriptRoot/LeaseProof.ps1"
. "$PSScriptRoot/InterruptProof.ps1"
$setting=(Invoke-ProofApi board @{source=$source}).setting
$setting.page=2
$null=Invoke-ProofApi configure $setting
if((Invoke-ProofApi board @{source=$source}).preflight -ne 'Version'){throw 'Stale version shown as valid'}
Write-Host 'Old version invalidated on board before next dispatch PASS'
Invoke-ProofSql $sdb "INSERT INTO hwjy_nd_history.Product(id,company_id,pcode,catgory_id,``delete``) VALUES (2,8308,'C2',1,0),(3,8308,'C3',1,0),(4,8308,'C4',1,0),(5,8308,'C5',1,0)"
$null=Dispatch-Proof full
Invoke-ProofTick
$multi=(Invoke-ProofApi board @{source=$source}).runs.items|Where-Object table -eq Product |Select-Object -First 1
if($multi.staged -ne 5 -or $multi.published -ne 5 -or ($multi.recentBatches.rows -join ',') -ne '1,2,2'){throw 'Page boundary'}
Invoke-ProofSql $sdb "UPDATE hwjy_nd_history.Product SET pcode='C2X' WHERE id=2; DELETE FROM hwjy_nd_history.Product WHERE id=3"
$null=Dispatch-Proof full
Invoke-ProofTick
$delta=(Invoke-ProofApi board @{source=$source}).runs.items|Where-Object table -eq Product |Select-Object -First 1
$observed=Invoke-ProofApi browse @{source=$source;table='Product'}
if($delta.published -ne 4 -or $delta.absent -ne 1 -or $delta.changed -ne 1 -or $observed.total -ne 4){throw 'Reconciliation'}
Write-Host 'Three pages 2+2+1, corrected prior key, one missing, 4 governed PASS'
$blockedTask=Dispatch-Proof full
if((docker --context desktop-linux inspect -f '{{index .Config.Labels "hwjy.formal-proof"}}' $odb) -cne $tag){throw 'Wrong ODS'}
try{
 $null=docker --context desktop-linux pause $odb
 if($LASTEXITCODE){throw 'Could not pause fixture'}
 $attempt=@(& dotnet $app tick 2>&1)
 if(!$LASTEXITCODE -or (Read-Proof "SELECT state FROM int_nd_task WHERE id=$blockedTask") -ne 'Failed'){throw 'Outage not observed'}
}finally{
 $null=docker --context desktop-linux unpause $odb
 if($LASTEXITCODE){throw 'ODS restart required'}
}
$null=Dispatch-Proof retry $blockedTask
Invoke-ProofTick
$recovered=Read-Proof "SELECT run_id FROM int_nd_task WHERE id=$blockedTask AND state='Done'"
if(!$recovered -or (Read-Proof "SELECT COUNT(*) FROM hw_ods.int_nd_permit WHERE round_id=$recovered") -ne 1 -or
 (Invoke-ProofApi browse @{source=$source;table='Product'}).total -ne 4){throw 'ODS recovery'}
Write-Host 'Paused ODS process, task failed, unpaused and retried, single permit and 4 records PASS'
Stop-ProofAgent
$round=(Invoke-ProofApi browse @{source=$source;table='Product'}).round