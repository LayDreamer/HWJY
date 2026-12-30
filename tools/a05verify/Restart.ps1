#Requires -Version 7.4
# Only after Audit.ps1 Before, with the owned services up.
. "$PSScriptRoot/../a05lab/Client.ps1"
$run="$PSScriptRoot/../a05lab/Lab.ps1"
if (!(Test-Path "$evidence/db-Before.tsv")) { throw 'Complete Audit Before first' }
& $run Stop
& $run RejectRollback
& $run Down
& $run Up
& "$PSScriptRoot/Audit.ps1" After
& $run Verify
try {
    & $run Start -ApiOnly
    . "$PSScriptRoot/../a05lab/Client.ps1"
    $auth=Connect-A05 region
    $headers=@{Authorization=$auth}
    $scope=Invoke-RestMethod "$api/api/admin/stocktake/scope" -Headers $headers -NoProxy -MaximumRedirection 0
    $body=@{expectedOrgId=$scope.data.orgId;keyword='2026-10';page=1;size=100} | ConvertTo-Json
    $result=Invoke-RestMethod "$api/api/admin/stocktake/page" -Body $body -Method Post -ContentType application/json -Headers $headers -NoProxy -MaximumRedirection 0
    $tasks=@($result.data.items | Where-Object {$_.plan.category -eq 'channel1' -and $_.plan.warehouse -eq 'W01' -and $_.plan.cycle -eq 'first'})
    if (!$tasks.Count) {throw 'Browser reference not found'}
    foreach ($row in $tasks) {
        $body=@{expectedOrgId=$scope.data.orgId;id=$row.id} | ConvertTo-Json
        $result=Invoke-RestMethod "$api/api/admin/stocktake/detail" -Body $body -Method Post -ContentType application/json -Headers $headers -NoProxy -MaximumRedirection 0
        $t=$result.data.task
        if (!$result.success -or $t.version -ne 5 -or $t.approved -ne 100 -or $t.comparison.afterCutoff -ne 99 -or !$t.comparison.eligible -or $result.data.history.Count -ne 5) {throw 'Browser reference changed'}
        Write-A05Evidence "PASS restarted Host login and detail recheck $($row.plan.batchId): v5, 5 history, approved=100, afterCutoff=99"
    }
} finally { & $run Stop -ApiOnly }
& $run Down
