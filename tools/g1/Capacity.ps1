# Dedicated independent single-object Line fixture. Never modifies the two 40-table sources.
if (!$r1 -or !$state.source.mirror -or !$verified.source -or !$verified.main -or !$verified.ods) {throw 'R1 identity required'}
$run=[guid]::NewGuid().ToString('N')
$digits='(SELECT 0 n UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9)'
$history=@{}
foreach($count in 49999,50000,50001,100000) {
    $seed="USE hwjy_nd_volume; START TRANSACTION;
    DELETE FROM Line WHERE company_id=9309 AND id>0 AND id<=100000;
    INSERT INTO Line(id,company_id,line_id,status,bind_time)
    SELECT n,9309,n,1,NULL FROM (SELECT 1+a.n+10*b.n+100*c.n+1000*d.n+10000*e.n n FROM $digits a CROSS JOIN $digits b CROSS JOIN $digits c CROSS JOIN $digits d CROSS JOIN $digits e) g WHERE n<=$count ORDER BY n;
    COMMIT;"
    Invoke-LocalSql source $seed
    Invoke-LocalSql source "EXPLAIN SELECT id,company_id,line_id,status,bind_time FROM Line FORCE INDEX(ix_scope) WHERE company_id=9309 AND id>123 ORDER BY id LIMIT 500" g1_volume_read hwjy_nd_volume
    $clock=[Diagnostics.Stopwatch]::StartNew()
    $job="capacity-$run-$count"
    Invoke-G1 @('capture','volume',$job)
    $elapsed=$clock.ElapsedMilliseconds
    $row=Invoke-LocalSql ods "SELECT r.id,r.row_count,COUNT(b.id),SUM(b.row_count),r.added,r.changed,r.absent FROM int_run r JOIN int_checkpoint c ON c.scope_version_id=r.id JOIN ods_batch b ON b.run_id=r.id AND b.attempt_no=r.attempt_no AND b.state='Published' WHERE r.source_object_id=601 AND r.schedule_key='$job' AND r.state='Published' GROUP BY r.id" g1_ods_query hwjy_g1_capture
    $id,$rows,$n,$staged,$added,$changed,$absent=$row -split '\s+'
    if (!$id -or $rows -ne "$count" -or $staged -ne "$count" -or [int]$n -ne [math]::Ceiling($count/500)) {throw 'Manifest'}
    $history[$count]=$id
    $actual=Invoke-LocalSql main "SELECT COUNT(*),MIN(row_id),MAX(row_id),COUNT(DISTINCT row_id) FROM v_nd_fact WHERE org_id=726122800001001 AND scope_version_id=$id AND object_id=601" g1_query hwjy_g1_main
    if ($actual -ne "$count`t1`t$count`t$count") {throw 'Projected keys'}
    # Explain the exact join under the read account without granting SHOW VIEW.
    Invoke-LocalSql main "EXPLAIN SELECT f.row_id FROM std_nd_slice s JOIN std_nd_fact f ON f.org_id=s.org_id AND f.object_id=s.object_id AND f.scope_version_id=s.material_round WHERE s.org_id=726122800001001 AND s.scope_version_id=$id AND s.object_id=601 AND f.row_id>1000 ORDER BY f.row_id LIMIT 100" g1_query hwjy_g1_main
    Write-Host "Capacity rows=$rows round=$id batches=$n staged=$staged added=$added changed=$changed absent=$absent query=PASS elapsedMs=$elapsed"
    foreach ($server in 'source','main','ods') {
        $stats=Invoke-Engine stats --no-stream --format '{{.MemUsage}} {{.BlockIO}}' $state[$server].id
        Write-Host "Docker $server $stats"
    }
}
foreach ($count in 49999,50000,50001,100000) {
    $watch=[Diagnostics.Stopwatch]::StartNew()
    Invoke-G1 @('restore','volume',$history[$count])
    Write-Host "History expected=$count elapsedMs=$($watch.ElapsedMilliseconds)"
}
