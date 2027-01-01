#requires -Version 7.2
# Only the synthetic R1 Sandbox created for the dedicated Data02 checkout.
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$false
. "$PSScriptRoot/../environment/paths.ps1"
$layout=Get-Layout $PWD.Path
$common=git rev-parse --path-format=absolute --git-common-dir
if($LASTEXITCODE -or !$common){throw 'Missing Git identity'}
$project=Split-Path (Split-Path $common)
$expected=Join-Path $project 'Worktrees' 'HWJY-DATA-BATCH-02' 'Source'
if($layout.Root -ne $expected -or $layout.Root -ne [IO.Path]::GetFullPath("$PSScriptRoot/../..") -or
    $layout.Runtime -ne (Join-Path (Split-Path $expected) 'Runtime') -or
    $env:HWJY_G1_LAB_SLOT -cne 'r1' -or $env:HWJY_G1_ACCEPT_SLOT -cne 'parallel'){throw 'Isolation'}
$Lab=$true
. ./tools/g1/Local.ps1
. ./tools/g1/Provision.ps1
Open-LocalStack
Set-LocalEnvironment
if(!$verified.ods -or !$verified.main -or !$verified.source -or !$state.source.synthetic -or !$state.source.mirror -or
    (Get-Content "$homeDir/sandbox.ready" -Raw).Trim() -cne $state.source.uuid){throw 'Not R1'}
$env:HWJY_G103='isolated-v3'
$env:HWJY_G1_INTEGRATION='isolated-lab'
function Read-DataMain([string]$Sql){Invoke-LocalSql main $Sql g1_migrate hwjy_g1_main}
function Read-DataOds([string]$Sql){Invoke-LocalSql ods $Sql g1_migrate hwjy_g1_capture}
$binary='tools/Hwjy.G1/bin/R1/Release/net10.0/Hwjy.G1.dll'
if((Read-DataMain "SELECT IS_FREE_LOCK('hwjy-g103-worker')") -ne '1'){throw 'Busy'}
if(Read-DataMain (Get-Content database/mysql/experiments/collection/scheduler/20261231.902.check.sql -Raw)){throw 'Data migration preflight'}
Read-DataMain (Get-Content database/mysql/experiments/collection/scheduler/20261231.902.up.sql -Raw)
foreach($phase in 'data02-published','governing','after-main'){
    $job=Read-DataMain "INSERT INTO int_nd_task(org_id,alias_name,kind,state,period_sec,due_at,actor,selection)
      VALUES(726122800001001,'b_master','backfill','Queued',0,UTC_TIMESTAMP(6),726122800002001,JSON_OBJECT('Table','Product','First','1','Last','1')); SELECT LAST_INSERT_ID();"
    try{
        $env:HWJY_R1_PROBE=$phase
        $lines=@(& dotnet $binary tick 2>&1)
        if(!$LASTEXITCODE -or !($lines -match "Interrupt $phase pid=")){$lines;throw "No interrupt $phase"}
    }finally{$env:HWJY_R1_PROBE=$null}
    $round=Read-DataOds "SELECT id FROM int_run WHERE id=round_id AND schedule_key='nd-$job-1' AND state='Published'"
    if(!$round){throw 'Not published'}
    $applied=Read-DataMain "SELECT COUNT(*) FROM std_projection_applied WHERE scope_version_id=$round AND visible=1"
    if([int]$applied -ne [int]($phase -eq 'after-main')){throw 'Wrong interruption point'}
    Read-DataMain "UPDATE int_nd_task SET heartbeat=UTC_TIMESTAMP(6)-INTERVAL 100 SECOND WHERE id=$job AND fence=1 AND state='Running'"
    Read-DataOds "UPDATE int_projection_work SET lease_until=UTC_TIMESTAMP(6)-INTERVAL 1 SECOND WHERE scope_version_id=$round AND state='Running'"
    Invoke-G1 @('tick')
    Invoke-G1 @('tick')
    if((Read-DataMain "SELECT COUNT(*) FROM int_nd_task WHERE id=$job AND fence=2 AND state='Done' AND run_id=$round") -ne '1' -or
        (Read-DataOds "SELECT COUNT(*) FROM int_nd_permit WHERE round_id=$round AND task_fence=1") -ne '1' -or
        (Read-DataOds "SELECT COUNT(*) FROM int_projection_work WHERE scope_version_id=$round AND state='Done'") -ne '1' -or
        (Read-DataMain "SELECT COUNT(*) FROM std_projection_applied WHERE scope_version_id=$round AND visible=1") -ne '1'){throw 'Recovery'}
    Write-Host "PASS $phase job=$job round=$round before=$applied fence=2 published once, governed once, acknowledged"
}
function Test-DataReplay([bool]$Corrupt){
    $id=Read-DataMain "INSERT INTO int_nd_task(org_id,alias_name,kind,state,period_sec,due_at,actor,run_id)
        VALUES(726122800001001,'b_master','replay','Queued',0,UTC_TIMESTAMP(6),726122800002001,$round);SELECT LAST_INSERT_ID()"
    & dotnet $binary tick
    if($LASTEXITCODE -and !$Corrupt){throw "Replay process failed"}
    $result=Read-DataMain "SELECT CONCAT(state,IFNULL(last_error,'')) FROM int_nd_task WHERE id=$id"
    if($Corrupt){
        if($result -ne 'FailedG1.Replay'){throw "Wrong failure $result"}
        Read-DataMain "UPDATE int_nd_task SET state='Cancelled' WHERE id=$id AND state='Failed'"
    }elseif($result -ne 'Done'){throw "Replay $result"}
}
Test-DataReplay $false
$material=Read-DataMain "SELECT material_round FROM std_nd_slice WHERE scope_version_id=$round AND object_id=502"
$where="scope_version_id=$material AND object_id=502 AND row_id=1"
try{
    Read-DataMain "UPDATE std_nd_fact SET fields_json=JSON_SET(fields_json,'$.data02Fault','changed') WHERE $where"
    Test-DataReplay $true
}finally{Read-DataMain "UPDATE std_nd_fact SET fields_json=JSON_REMOVE(fields_json,'$.data02Fault') WHERE $where"}
Test-DataReplay $false
Write-Host 'PASS same-count field mutation detected; restored replay succeeds'
# Exercise the real SQL comparison with the count unchanged, then undo only this synthetic edit.
try{
    Read-DataMain "UPDATE std_nd_fact SET row_id=900000000001 WHERE $where"
    Test-DataReplay $true
}finally{Read-DataMain "UPDATE std_nd_fact SET row_id=1 WHERE scope_version_id=$material AND object_id=502 AND row_id=900000000001"}
Test-DataReplay $false
Write-Host 'PASS replaced primary key, no count change'
$other=Read-DataMain "SELECT observation_id FROM std_nd_fact WHERE scope_version_id=$material AND object_id=502 AND row_id=2"
$self=Read-DataMain "SELECT observation_id FROM std_nd_fact WHERE $where"
if(!$other -or !$self -or $other -eq $self){throw 'Distinct records required'}
try{
    Read-DataMain "UPDATE std_nd_fact SET observation_id=$other WHERE $where"
    Test-DataReplay $true
}finally{Read-DataMain "UPDATE std_nd_fact SET observation_id=$self WHERE $where"}
Test-DataReplay $false
Write-Host 'PASS missing observation offset by duplicate'
$issue=Read-DataMain "SELECT q.id FROM dq_issue q JOIN v_nd_fact f ON f.input_id=q.detected_scope_version_id AND f.observation_id=q.observation_id AND f.object_id=q.source_object_id WHERE f.scope_version_id=$round ORDER BY q.id LIMIT 1"
if(!$issue){throw 'Missing issue fixture'}
$origin=Read-DataMain "SELECT source_object_id FROM dq_issue WHERE id=$issue"
try{
    Read-DataMain "UPDATE dq_issue SET source_object_id=900000000002 WHERE id=$issue"
    Test-DataReplay $true
}finally{Read-DataMain "UPDATE dq_issue SET source_object_id=$origin WHERE id=$issue"}
Test-DataReplay $false
Write-Host 'PASS same issue count, wrong object rejected, restored edition accepted'

# A later publication must not be attributed to an older schedule. A revoked
# policy or changed command must not get a new agent permit.
foreach($fault in 'scope','policy','later'){
    $old=Read-DataMain "INSERT INTO int_nd_task(org_id,alias_name,kind,state,period_sec,due_at,actor,selection)
      VALUES(726122800001001,'b_master','backfill','Queued',0,UTC_TIMESTAMP(6),726122800002001,JSON_OBJECT('Table','Product','First','1','Last','1')); SELECT LAST_INSERT_ID();"
    try{
        $env:HWJY_R1_PROBE='data02-published'
        $events=@(& dotnet $binary tick 2>&1)
        if(!$LASTEXITCODE -or !($events -match 'Interrupt data02-published pid=')){throw "Missing probe $fault"}
    }finally{$env:HWJY_R1_PROBE=$null}
    $prior=Read-DataOds "SELECT id FROM int_run WHERE id=round_id AND schedule_key='nd-$old-1' AND state='Published'"
    if(!$prior){throw 'Missing publication'}
    if($fault -eq 'scope'){
        Read-DataMain "UPDATE int_nd_task SET selection=JSON_SET(selection,'$.Last','2') WHERE id=$old"
        $expected='G1.Stale'
    }elseif($fault -eq 'policy'){
        Read-DataMain "UPDATE int_nd_task SET policy_revision=0 WHERE id=$old"
        $expected='G1.Scope'
    }else{
        Invoke-G1 @('capture','b_master',('later-'+[guid]::NewGuid().ToString('N')))
        $latest=Read-DataMain "SELECT scope_version_id FROM std_projection_applied WHERE projector_id='b_master' AND visible=1 ORDER BY publish_seq DESC LIMIT 1"
        if(!$latest -or $latest -eq $prior){throw 'Later round required'}
    }
    Read-DataMain "UPDATE int_nd_task SET heartbeat=UTC_TIMESTAMP(6)-INTERVAL 100 SECOND WHERE id=$old AND fence=1 AND state='Running'"
    & dotnet $binary tick
    if($LASTEXITCODE -and $fault -eq 'later'){throw "Late replay process failed"}
    if($fault -ne 'later'){
        if((Read-DataMain "SELECT COUNT(*) FROM int_nd_task WHERE id=$old AND state='Failed' AND last_error='$expected' AND fence=2") -ne '1'){throw "Not fenced $fault"}
        Read-DataMain "UPDATE int_nd_task SET state='Cancelled' WHERE id=$old AND state='Failed'"
        Invoke-G1 @('tick')
    }else{
        if((Read-DataMain "SELECT COUNT(*) FROM int_nd_task WHERE id=$old AND state='Done' AND run_id=$prior AND fence=2") -ne '1'){throw 'Wrong round'}
    }
    if((Read-DataOds "SELECT COUNT(*) FROM int_nd_permit WHERE task_key='nd-$old-1'") -ne '1' -or
        (Read-DataMain "UPDATE int_nd_task SET heartbeat=UTC_TIMESTAMP(6) WHERE id=$old AND fence=1 AND state='Running'; SELECT ROW_COUNT()") -ne '0'){throw 'Old owner'}
    Write-Host "PASS $fault old fence rejected, task=$old published=$prior permit=1"
}

# Separate single-object capacity fixture, never any of the 40-table databases.
if((Invoke-LocalSql source 'SELECT COUNT(*) FROM hwjy_nd_volume.Line') -ne '0'){throw 'Capacity fixture not empty'}
$digits='(SELECT 0 n UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9)'
Invoke-LocalSql source "INSERT INTO hwjy_nd_volume.Line(id,company_id,line_id,status,bind_time)
    SELECT n,9309,n,1,NULL FROM (SELECT 1+a.n+10*b.n+100*c.n+1000*d.n+10000*e.n n FROM $digits a CROSS JOIN $digits b CROSS JOIN $digits c CROSS JOIN $digits d CROSS JOIN $digits e) g WHERE n<=10001 ORDER BY n"
$cap='data02-'+[guid]::NewGuid().ToString('N')
Invoke-G1 @('capture','volume',$cap)
$edition=Read-DataOds "SELECT id FROM int_run WHERE schedule_key='$cap' AND state='Published' AND row_count=10001 AND source_object_id=601"
if(!$edition){throw 'No capacity edition'}
$digests=foreach($i in 1,2){
    $task=Read-DataMain "INSERT INTO int_nd_task(org_id,alias_name,kind,state,period_sec,due_at,actor,run_id)
        VALUES(726122800001001,'volume','replay','Queued',0,UTC_TIMESTAMP(6),726122800002001,$edition);SELECT LAST_INSERT_ID()"
    $messages=Invoke-G1 @('tick')
    if((Read-DataMain "SELECT state FROM int_nd_task WHERE id=$task") -ne 'Done'){throw 'Capacity replay failed'}
    $messages | Where-Object {$_ -match "^Replay round=$edition rows=10001 digest="}
}
if(@($digests).Count -ne 2 -or $digests[0] -cne $digests[1]){throw 'Unstable digest'}
Write-Host "PASS 51 pages twice $($digests[0])"
