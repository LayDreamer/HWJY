#Requires -Version 7.4
. "$PSScriptRoot/../a05lab/Client.ps1"
. "$PSScriptRoot/../a05lab/Database.ps1"
Assert-A05Db
$owner=Connect-A05 owner
$warehouse=Connect-A05 warehouse
$org=(Invoke-RestMethod "$api/api/admin/stocktake/scope" -Headers @{Authorization=$owner} -NoProxy -MaximumRedirection 0).data.orgId
if (!$org) {throw 'No scope'}
$file="$evidence/client-timeout.txt"
function Send-A05Body([string]$Action,[string]$Actor,$Body,[string]$RequestKey) {
    $head=@{Authorization=$Actor;'Idempotency-Key'=$RequestKey}
    $r=Invoke-RestMethod "$api/api/admin/stocktake/$Action" -ContentType 'application/json;charset=utf-8' -Method Post -Body $Body -Headers $head -NoProxy -SkipHttpErrorCheck -MaximumRedirection 0
    if (!$r.success) {throw "Unexpected $Action $($r.code)"}
    return $r.data
}
$inputPlan=@{category='semi';cycle='special';period='2026-03';cutoff='2026-03-31T23:59:59+08:00';scopeVersion='V1';warehouse='W01';bin='B01';productCode='00018';batchId='OLD-01';evidenceRef='TEST-REF-01'}
foreach($cat in 'material','wip','semi'){
    $inputPlan.category=$cat
    $json=@{expectedOrgId=$org;plan=$inputPlan}|ConvertTo-Json -Compress
    $r=Send-A05Body create $owner $json ([guid]::NewGuid().ToString())
    if ($r.id -notmatch '^\d+$' -or $r.version -ne 1) {throw 'Invalid isolated row'}
}
$body=@{expectedOrgId=$org;id=$r.id;version=1;lines=@(@{mode='batch';quantity=100;unit='瓶'});reason='复点';evidenceRef='TEST-REF-01'}|ConvertTo-Json -Depth 5 -Compress
$key=[guid]::NewGuid().ToString()
$hold=Start-ThreadJob -ArgumentList @($source,$r.id) -ScriptBlock {
    param($root,$id)
    Set-Location $root
    . ./tools/a05lab/Database.ps1
    $null=Invoke-A05Sql "START TRANSACTION; SELECT Id FROM mkt_st_task WHERE Id=$id FOR UPDATE; SELECT GET_LOCK('a05_timeout_probe',1); SELECT SLEEP(5); COMMIT; SELECT RELEASE_LOCK('a05_timeout_probe');"
}
try {
    for ($i=0;$i -lt 60;$i++) {
        if ((Invoke-A05Sql "SELECT IS_USED_LOCK('a05_timeout_probe') IS NOT NULL") -eq '1') {break}
        Start-Sleep -Milliseconds 200
    }
    if ($i -eq 60) {throw "Could not confirm owned row lock $($hold.State)"}
    $handler=[Net.Http.HttpClientHandler]::new()
    $handler.UseProxy=$false
    $handler.AllowAutoRedirect=$false
    $client=[Net.Http.HttpClient]::new($handler)
    $client.Timeout=[timespan]::FromMilliseconds(500)
    $client.DefaultRequestHeaders.Add('Authorization',$warehouse)
    $client.DefaultRequestHeaders.Add('Idempotency-Key',$key)
    $payload=[Net.Http.StringContent]::new($body,[Text.Encoding]::UTF8,'application/json')
    $timedOut=$false
    try { $null=$client.PostAsync("$api/api/admin/stocktake/report",$payload).GetAwaiter().GetResult() }
    catch [OperationCanceledException] { $timedOut=$true }
    finally {$client.Dispose();$payload.Dispose()}
    if (!$timedOut) {throw 'No real client deadline observed'}
} finally {
    $null=Wait-Job $hold -Timeout 30
    if ($hold.State -ne 'Completed') {throw 'Isolated lock did not complete'}
    Remove-Job $hold
}
for($i=0;$i -lt 15;$i++){
    $before=Invoke-A05Sql "SELECT Revision FROM mkt_st_task WHERE Id=$($r.id)"
    if($before -eq '2') {break}
    Start-Sleep -Milliseconds 200
}
$receipt=Send-A05Body report $warehouse $body $key
$values=Invoke-A05Sql "SELECT CONCAT_WS('/',Revision,(SELECT COUNT(*) FROM mkt_st_history h WHERE h.TaskId=t.Id AND Action='report'),(SELECT COUNT(*) FROM mkt_st_receipt r WHERE r.TaskId=t.Id AND Revision=2)) FROM mkt_st_task t WHERE Id=$($r.id)"
if ($values -ne '2/1/1' -or $receipt.version -ne 2) {throw 'Duplicate write'}
"PASS HTTP 500ms client deadline, observed revision before retry $before, same-key retry revision/report rows/receipts=$values. Material + WIP + semi special tasks created." | Tee-Object -FilePath $file
