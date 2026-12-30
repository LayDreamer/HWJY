#Requires -Version 7.4
param([ValidateSet('Before','After')][string]$Stage='Before')
. "$PSScriptRoot/../a05lab/Database.ps1"
Assert-A05Db
$counts=Invoke-A05Sql @"
SELECT 'task',COUNT(*),SUM(Revision),SUM(CRC32(Payload)) FROM mkt_st_task
UNION ALL SELECT 'history',COUNT(*),SUM(Revision),SUM(CRC32(Detail)) FROM mkt_st_history
UNION ALL SELECT 'source',COUNT(*),COUNT(DISTINCT SourceVersion),SUM(CRC32(CONCAT_WS('|',OrgId,SubjectId,Ledger,Category,Period,Authority,CutoffUtc))) FROM mkt_st_source
UNION ALL SELECT 'item',COUNT(*),COUNT(DISTINCT PhysicalKey),SUM(CRC32(PhysicalKey)) FROM mkt_st_item
UNION ALL SELECT 'receipt',COUNT(*),SUM(Revision),SUM(CRC32(Result)) FROM mkt_st_receipt;
"@
$counts | Set-Content "$evidence/db-$Stage.tsv"
if ($Stage -eq 'After') {
    if (Compare-Object (Get-Content "$evidence/db-Before.tsv") $counts) {throw 'Restart changed data'}
    Write-A05Evidence 'PASS restart retains all five table counts and content checks'
    return
}
$bad=Invoke-A05Sql @"
SELECT COUNT(*) FROM mkt_st_task t WHERE t.Revision<>(SELECT count(*) FROM mkt_st_history h WHERE h.TaskId=t.Id)
 OR t.Revision<>JSON_EXTRACT(t.Payload,'$.Revision') OR t.State<>JSON_UNQUOTE(JSON_EXTRACT(t.Payload,'$.Status'));
SELECT COUNT(*) FROM mkt_st_history h LEFT JOIN mkt_st_receipt r ON h.TaskId=r.TaskId AND h.Revision=r.Revision WHERE r.RequestKey IS NULL;
SELECT COUNT(*) FROM mkt_st_receipt r JOIN mkt_st_history h ON h.TaskId=r.TaskId AND h.Revision=r.Revision
 WHERE JSON_EXTRACT(r.Result,'$.Version')<>h.Revision OR JSON_EXTRACT(r.Result,'$.Status')<>JSON_EXTRACT(h.Detail,'$.Status');
SELECT COUNT(*) FROM mkt_st_history h JOIN mkt_st_task t ON t.Id=h.TaskId WHERE h.Action='precheck' AND t.Cycle<>'first';
SELECT COUNT(*) FROM mkt_st_history h WHERE h.Action='approve' AND NOT EXISTS (
 SELECT 1 FROM mkt_st_history f WHERE f.TaskId=h.TaskId AND f.Revision<h.Revision AND f.Action='finance'
 AND f.Actor<>h.Actor AND NOT EXISTS (SELECT 1 FROM mkt_st_history x WHERE x.TaskId=h.TaskId AND x.Revision>f.Revision AND x.Revision<h.Revision AND x.Action NOT IN ('precheck')));
SELECT COUNT(*) FROM admincore_host_log.base_operation_log WHERE ApiPath LIKE 'api/admin/stocktake/%'
 AND (NULLIF(Params,'') IS NOT NULL OR NULLIF(Result,'') IS NOT NULL OR Msg NOT LIKE 'trace=% code=%');
SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='admincore_host' AND table_name NOT REGEXP '^(base_|p0_|mkt_st_|pub_g0_)';
"@
$bad | Set-Content "$evidence/invariants.tsv"
if ($bad.Count -ne 7 -or @($bad | Where-Object {$_ -ne '0'}).Count) {throw 'History, authority or audit invariant failed'}
$logs=Invoke-A05Sql "SELECT SUBSTRING_INDEX(SUBSTRING_INDEX(Msg,' ',1),'=',-1),SUBSTRING_INDEX(ApiPath,'/',-1),StatusCode FROM admincore_host_log.base_operation_log WHERE ApiPath LIKE 'api/admin/stocktake/%'"
$index=@{}
foreach ($record in $logs) {
    $id,$action,$code=$record -split "`t"
    if ($index.ContainsKey($id)) {throw 'Duplicate audit trace'}
    $index[$id]="$action $code"
}
$checks=foreach ($f in Get-ChildItem "$evidence/api-*.log") {
    $requests=0;$matched=0
    foreach ($line in (Get-Content $f.FullName)) {
        if ($line -match '^HTTP (\w+) (\d+) [^ ]* ([a-zA-Z0-9:_-]+)$') {
            $requests++
            if ($index[$Matches[3]] -eq "$($Matches[1]) $($Matches[2])") {$matched++}
        }
    }
    "$($f.Name) requested=$requests matched=$matched"
    if ($requests -lt 1 -or $requests -ne $matched) {throw "Missing audit match in $($f.Name) $matched/$requests"}
}
$checks | Set-Content "$evidence/audit-match.txt"
Invoke-A05Sql "SELECT SUBSTRING_INDEX(ApiPath,'/',-1),StatusCode,COUNT(*),SUM(Params IS NOT NULL),SUM(Result IS NOT NULL) FROM admincore_host_log.base_operation_log WHERE ApiPath LIKE 'api/admin/stocktake/%' GROUP BY ApiPath,StatusCode ORDER BY 1,2" | Set-Content "$evidence/audit.tsv"
Invoke-A05Sql @"
SELECT t.Category,t.Period,t.Warehouse,t.BatchId,t.Cycle,t.State,t.Revision,
 t.Payload->>'$.Snapshot.Book',t.Payload->>'$.Snapshot.Nanda',t.Payload->>'$.Snapshot.EtsCodes',t.Payload->>'$.Snapshot.EtsComparable',
 t.Payload->>'$.Count.Total',t.Payload->>'$.Count.Difference',t.Payload->>'$.Approved',t.Payload->>'$.Snapshot.Received',t.Payload->>'$.Snapshot.Shipped',
 h.Detail->>'$.Check.AfterCutoff',h.Detail->>'$.Check.Eligible',h.Detail->>'$.Check.Errors'
 FROM mkt_st_task t JOIN mkt_st_history h ON t.Id=h.TaskId AND h.Revision=t.Revision ORDER BY t.Id;
"@ | Set-Content "$evidence/reconciliation.tsv"
Invoke-A05Sql "SELECT Action,COUNT(*) FROM mkt_st_history GROUP BY Action ORDER BY Action" | Set-Content "$evidence/history.tsv"
$writes=Invoke-A05Sql "SELECT object_name,count_insert,count_update,count_delete FROM performance_schema.table_io_waits_summary_by_table WHERE object_schema='admincore_host' AND count_write>0 ORDER BY object_name"
$writes | Set-Content "$evidence/writes.tsv"
if (!$writes -or !$checks) { throw 'No statement evidence' }
$counts
$checks
Write-A05Evidence 'PASS history/revision, receipt consistency, finance separation, first-cycle check, schema allowlist and log redaction'

