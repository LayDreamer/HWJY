# Invoked only from the verified lab. Two published objects with a shared snapshot.
if(!$r1 -or !$verified.source -or !$verified.main -or !$verified.ods){throw 'Unverified stack'}
$digits='(SELECT 0 n UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9)'
$history=@()
foreach($size in 1500,100000,100000){
    if($history.Count -lt 2){
        Invoke-LocalSql source "USE hwjy_nd_volume;
            START TRANSACTION;
            DELETE FROM Product WHERE company_id=9409 AND id BETWEEN 1 AND 100000;
            DELETE FROM Catgory WHERE company_id=9409 AND id BETWEEN 1 AND 100;
            INSERT INTO Catgory(id,company_id,parent_id,name)
              SELECT 1+a.n+10*b.n,9409,0,'Synthetic' FROM $digits a CROSS JOIN $digits b;
            INSERT INTO Product(id,company_id,catgory_id,name,pcode,``delete``)
             SELECT n,9409,IF(n=1001,999,1+MOD(n,100)),'Synthetic',CONCAT('SKU',n),0
             FROM (SELECT 1+a.n+10*b.n+100*c.n+1000*d.n+10000*e.n n FROM $digits a CROSS JOIN $digits b CROSS JOIN $digits c CROSS JOIN $digits d CROSS JOIN $digits e) x WHERE n<=$size ORDER BY n;
             COMMIT;"
    }
    $watch=[Diagnostics.Stopwatch]::StartNew()
    $job='related-'+[guid]::NewGuid().ToString('N')
    Invoke-G1 @('capture','bulk',$job)
    $elapsed=$watch.ElapsedMilliseconds
    $row=Invoke-LocalSql ods "SELECT MIN(r.id),SUM(b.row_count),COUNT(*),COUNT(DISTINCT r.snapshot_id),COUNT(DISTINCT r.source_object_id)
       FROM int_run r JOIN ods_batch b ON b.run_id=r.id AND b.attempt_no=r.attempt_no AND b.state='Published'
       WHERE r.source_object_id IN (611,612) AND r.schedule_key='$job' AND r.state='Published'" g1_ods_query hwjy_g1_capture
    $id,$total,$batches,$snapshots,$objects=$row -split '\s+'
    if(!$id -or $total -ne ($size+100).ToString() -or [int]$batches -ne (1+[math]::Ceiling($size/500)) -or $objects -ne 2 -or $snapshots -ne 1){throw 'Related manifest'}
    $check=Invoke-LocalSql main "SELECT COUNT(*),COUNT(DISTINCT row_id),SUM(review_note<>''),SUM(row_id=1001 AND review_note<>'') FROM v_nd_fact WHERE scope_version_id=$id AND object_id=612" g1_query hwjy_g1_main
    if($check -ne "$size`t$size`t1`t1"){throw 'Cross-batch membership'}
    $physical=Invoke-LocalSql main "SELECT COUNT(*) FROM std_nd_fact WHERE scope_version_id=$id AND object_id IN(611,612)" g1_query hwjy_g1_main
    if($history.Count -eq 2 -and $physical -ne 0){throw 'Immutable projection reuse'}
    Write-Host "Related PASS round=$id rows=$total batches=$batches snapshots=$snapshots issues=1 physical=$physical elapsedMs=$elapsed"
    $history+=$id
}
foreach($id in $history){Invoke-G1 @('restore','bulk',$id)}
