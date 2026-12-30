# Dedicated G103 R1 only. Unique schedules, no deletion of runs, batches, volumes or logs.
if (!$r1 -or !$state.source.mirror -or !$verified.source -or !$verified.ods -or !$verified.main) {throw 'R1 only'}
$env:HWJY_G1_INTEGRATION='isolated-lab'
$label='r1-'+[guid]::NewGuid().ToString('N')
$tool='tools/Hwjy.G1/bin/R1/Release/net10.0/Hwjy.G1.dll'
function Read-R1Main([string]$Sql) { Invoke-LocalSql main $Sql g1_migrate hwjy_g1_main }
function Read-R1Ods([string]$Sql) { Invoke-LocalSql ods $Sql g1_migrate hwjy_g1_capture }
if ((Read-R1Main "SELECT IS_FREE_LOCK('hwjy-g103-worker')") -ne '1') {throw 'Stop the R1 worker first'}
foreach ($phase in 'reading','staged','before-publish','after-publish','after-main') {
    $key="$label-$phase"
    $alias=if($phase -eq 'staged') {'volume'} else {'b_pack'}
    $object=if ($alias -eq 'volume') {601} else {506}
    $previous=Read-R1Ods "SELECT scope_version_id FROM int_checkpoint WHERE source_object_id=$object"
    try {
        $env:HWJY_R1_PROBE=$phase
        $events=@(& dotnet $tool capture $alias $key 2>&1 | Where-Object {$_ -match 'Interrupt|Published |G1.Collection'})
        $events | ForEach-Object {Write-Host $_}
        if (!($events -match "Interrupt $phase pid=") -or (!$LASTEXITCODE -and $phase -ne 'after-publish')) {throw "No $phase interruption"}
    } finally {$env:HWJY_R1_PROBE=$null}
    $rid=Read-R1Ods "SELECT id FROM int_run WHERE schedule_key='$key' AND source_object_id=$object"
    if (!$rid) {throw 'Missing run'}
    $current=Read-R1Ods "SELECT scope_version_id FROM int_checkpoint WHERE source_object_id=$object"
    $batches=Read-R1Ods "SELECT COUNT(*) FROM ods_batch b JOIN int_run r ON b.run_id=r.id WHERE r.round_id=$rid"
    if ($phase -like 'after-*') {
        if ($current -ne $rid) {throw 'Committed checkpoint not found'}
        if ($phase -eq 'after-main') {
            if ((Read-R1Main "SELECT COUNT(*) FROM std_projection_applied WHERE scope_version_id=$rid") -ne 1) {throw 'Missing main commit'}
            Read-R1Ods "UPDATE int_projection_work SET lease_until=UTC_TIMESTAMP(6)-INTERVAL 1 SECOND WHERE scope_version_id=$rid AND state='Running'"
        }
    } else {
        if ($current -ne $previous -or ($phase -ne 'reading' -and !$batches) -or ($phase -eq 'staged' -and $batches -ne '1')) {throw 'Checkpoint or stage violation'}
        Read-R1Ods "UPDATE int_checkpoint c JOIN int_run r ON r.source_object_id=c.source_object_id AND r.holder_id=c.holder_id AND r.fencing_token=c.fencing_token SET c.lease_until=UTC_TIMESTAMP(6)-INTERVAL 1 SECOND WHERE r.round_id=$rid AND r.state='Running'"
    }
    Write-Host "Interrupted phase=$phase prior=$previous checkpoint=$current round=$rid batches=$batches"
    Invoke-G1 @('capture',$alias,$key)
    if ((Read-R1Main "SELECT COUNT(*) FROM std_projection_applied WHERE scope_version_id=$rid AND visible=1") -ne '1' -or
        (Read-R1Ods "SELECT COUNT(*) FROM int_projection_work WHERE scope_version_id=$rid AND state='Done'") -ne '1') {throw 'Restart inconsistent'}
    if ($phase -eq 'staged') {
        if ((Read-R1Main "SELECT COUNT(*) FROM std_nd_slice WHERE object_id=601 AND scope_version_id=$rid AND material_round<>scope_version_id AND row_count=100000") -ne 1 -or (Read-R1Main "SELECT COUNT(*) FROM std_nd_fact WHERE scope_version_id=$rid AND object_id=601") -ne 0 -or (Read-R1Main "SELECT COUNT(*) FROM v_nd_fact WHERE scope_version_id=$rid AND object_id=601") -ne 100000) {throw 'Immutable reuse failed'}
        Write-Host "Reused unchanged round=$rid physical=0 logical=100000"
    }
    Write-Host "Restart $phase PASS round=$rid single effect"
}
function Start-R1Tick([string]$Hold,[string]$Test) {
    $env:HWJY_R1_HOLD=$Hold
    try {
        $job=Start-Process dotnet -ArgumentList $tool,'tick' -WindowStyle Hidden -PassThru -RedirectStandardOutput "$homeDir/$label-$Test.out" -RedirectStandardError "$homeDir/$label-$Test.err"
        if ($Hold) {
            for ($i=0;$i -lt 200;$i++) {
                if (Select-String -Quiet -LiteralPath "$homeDir/$label-$Test.out" -Pattern "Barrier $Hold") {return $job}
                if ($job.HasExited) {break}
                Start-Sleep -Milliseconds 80
            }
            throw "Missed $Test barrier"
        }
        return $job
    } finally {$env:HWJY_R1_HOLD=$null}
}
foreach($case in 'before-publish','after-publish','lost-lock','revoked','running-revoke') {
    $id=Read-R1Main "INSERT INTO int_nd_task(org_id,alias_name,kind,state,period_sec,due_at,actor) VALUES(726122800001001,'b_flow','periodic','Queued',90,UTC_TIMESTAMP(6),726122800002001); SELECT LAST_INSERT_ID();"
    if($case -eq 'revoked') {
        try {
            Read-R1Main "UPDATE int_nd_access SET company_id=0 WHERE role_id=726122800001003 AND alias_name='b_flow' AND company_id=8308"
            $job=Start-R1Tick '' $case
            if(!$job.WaitForExit(20000) -or (Read-R1Main "SELECT last_error FROM int_nd_task WHERE id=$id") -ne 'G1.Scope') {throw 'Stale permission'}
        } finally {Read-R1Main "UPDATE int_nd_access SET company_id=8308 WHERE role_id=726122800001003 AND alias_name='b_flow' AND company_id=0"}
        Read-R1Main "UPDATE int_nd_task SET state='Cancelled' WHERE id=$id AND state='Failed'"
        Write-Host "Revocation after queue PASS task=$id"
        continue
    }
    $hold=if ($case -in 'lost-lock','running-revoke') {'before-publish'} else {$case}
    $job=Start-R1Tick $hold $case
    if($case -eq 'running-revoke'){
        try {
            Read-R1Main "UPDATE int_nd_access SET company_id=0 WHERE role_id=726122800001003 AND alias_name='b_flow' AND company_id=8308"
            if(!$job.WaitForExit(20000) -or (Read-R1Main "SELECT last_error FROM int_nd_task WHERE id=$id") -ne 'G1.Scope' -or
                (Read-R1Ods "SELECT COUNT(*) FROM int_run WHERE schedule_key='nd-$id-1' AND state='Published'") -ne 0){throw 'Live revocation failed'}
        } finally {Read-R1Main "UPDATE int_nd_access SET company_id=8308 WHERE role_id=726122800001003 AND alias_name='b_flow' AND company_id=0"}
        Read-R1Main "UPDATE int_nd_task SET state='Cancelled' WHERE id=$id AND state='Failed'"
        Write-Host "Revocation during capture PASS task=$id"
        continue
    }
    if($case -eq 'lost-lock') {
        $second=Start-R1Tick '' 'contender'
        if(!$second.WaitForExit(10000) -or !$second.ExitCode -or !(Select-String -Quiet "$homeDir/$label-contender.err" -Pattern 'G1.Busy')) {throw 'Concurrent worker accepted'}
        $owner=Read-R1Main "SELECT IS_USED_LOCK('hwjy-g103-worker')"
        if (!$owner -or $owner -notmatch '^\d+$') {throw 'Unexpected owner'}
        Invoke-LocalSql main "KILL CONNECTION $owner"
    } else {
        Read-R1Main "UPDATE int_nd_task SET state='Cancelling' WHERE id=$id AND state='Running'"
    }
    if(!$job.WaitForExit(20000)) {throw 'Tick timeout'}
    $published=Read-R1Ods "SELECT COUNT(*) FROM int_run WHERE schedule_key='nd-$id-1' AND state='Published' AND id=round_id"
    $task=Read-R1Main "SELECT CONCAT_WS('/',state,cycle,COALESCE(run_id,'-'),COALESCE(last_error,'-')) FROM int_nd_task WHERE id=$id"
    Write-Host "Race $case id=$id published=$published task=$task"
    if ($case -eq 'lost-lock') {
        if ($published -ne 0) {throw 'Old execution published'}
        Read-R1Ods "UPDATE int_checkpoint c JOIN int_run r ON r.source_object_id=c.source_object_id AND r.holder_id=c.holder_id SET c.lease_until=UTC_TIMESTAMP(6)-INTERVAL 1 SECOND WHERE r.schedule_key='nd-$id-1' AND r.state='Running'"
        Read-R1Main "UPDATE int_nd_task SET heartbeat=UTC_TIMESTAMP(6)-INTERVAL 100 SECOND WHERE id=$id AND state='Running'"
        Invoke-G1 @('tick')
        if((Read-R1Main "SELECT COUNT(*) FROM int_nd_task WHERE id=$id AND state='Queued' AND cycle=2 AND fence=2") -ne 1) {throw 'No takeover'}
        Read-R1Main "UPDATE int_nd_task SET state='Cancelled' WHERE id=$id AND fence=2"
        Write-Host "Worker contention, disconnection and takeover PASS task=$id"
    } elseif ($task -notlike 'Cancelled/1/*' -or ($case -eq 'before-publish' -and $published -ne 0) -or
        ($case -eq 'after-publish' -and ($published -ne 1 -or $task -notlike '*/PublishedBeforeCancel'))) {throw 'Bad cancel outcome'}
}

# Deliberately modify one in-range and one out-of-range value, then restore both.
$fixture="hwjy_nd_mirror.Product"
if((Invoke-LocalSql source "SELECT COUNT(*) FROM $fixture WHERE company_id=8308 AND id IN(1,2) AND pcode IN('B-001.','B-002a ')") -ne 2) {throw 'Fixture drift'}
try {
    Invoke-LocalSql source "UPDATE $fixture SET pcode=CONCAT('R1-',pcode) WHERE company_id=8308 AND id IN(1,2)"
    $job=Read-R1Main "INSERT INTO int_nd_task(org_id,alias_name,kind,state,period_sec,due_at,actor,selection)
      VALUES(726122800001001,'b_master','backfill','Queued',0,UTC_TIMESTAMP(6),726122800002001,JSON_OBJECT('Table','Product','First','1','Last','1')); SELECT LAST_INSERT_ID();"
    Invoke-G1 @('tick')
    $version=Read-R1Main "SELECT run_id FROM int_nd_task WHERE id=$job AND state='Done'"
    if (!$version -or (Read-R1Main "SELECT COUNT(*) FROM v_nd_fact WHERE scope_version_id=$version AND object_id=502 AND (row_id=1 AND fields_json->>'$.pcode'='R1-B-001.' OR row_id=2 AND fields_json->>'$.pcode'='B-002a ')") -ne 2) {throw 'Range leak'}
    if ((Read-R1Ods "SELECT COUNT(*) FROM int_run WHERE round_id=$version AND source_object_id=502 AND changed=1 AND absent=0 AND row_count=6") -ne 1) {throw 'Range count mismatch'}
    Write-Host "Backfill PASS round=$version range=1..1 changed=1 absent=0 outside=unchanged"
} finally {
    Invoke-LocalSql source "UPDATE $fixture SET pcode=SUBSTRING(pcode,4) WHERE company_id=8308 AND id IN(1,2) AND LEFT(pcode,3)='R1-'"
    Invoke-G1 @('capture','b_master',("$label-reset"))
}
