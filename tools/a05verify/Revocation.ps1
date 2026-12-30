#Requires -Version 7.4
. "$PSScriptRoot/../a05lab/Client.ps1"
. "$PSScriptRoot/../a05lab/Database.ps1"
Assert-A05Db
$token=Connect-A05 delegate
$headers=@{Authorization=$token}
$scope=Invoke-RestMethod "$api/api/admin/stocktake/scope" -Headers $headers -NoProxy -MaximumRedirection 0
if (!$scope.success -or $scope.data.duty -ne 'delegate') {throw 'Delegate is unavailable'}
$org=$scope.data.orgId
$path="$evidence/revoke.log"
'Live permissions with original session and original expectedOrgId' | Set-Content $path
function Test-A05Page([string]$label,[bool]$ok) {
    $r=Invoke-RestMethod "$api/api/admin/stocktake/page" -Body (@{expectedOrgId=$org;page=1;size=100}|ConvertTo-Json) -Method Post -Headers $headers -ContentType application/json -NoProxy -SkipHttpErrorCheck -MaximumRedirection 0 -StatusCodeVariable code
    if ($ok -and (!$r.success -or !$r.data.items.Count)) {throw "Cannot read $label"}
    if (!$ok -and ($r.success -or $code -notin 401,403)) {throw "Unexpected read $label"}
    "$label page HTTP=$code success=$($r.success)" | Add-Content $path
    if ($ok) {return $r.data.items}
}
$user=850803000000000002
$role=850804000000000002
$orgA=850802000000000001
$orgB=850802000000000002
$rows=Test-A05Page 'initial' $true
$target=$rows | Where-Object {$_.status -eq 'unreported' -and $_.plan.batchId -eq 'OLD-01'} | Select-Object -First 1
if (!$target -or $target.id -notmatch '^\d+$') {throw 'Need an unreported lab row'}
$report=@{expectedOrgId=$org;id=$target.id;version=$target.version;lines=@(@{mode='batch';quantity=100;unit='瓶'});reason='复点';evidenceRef='TEST-REF-01'} | ConvertTo-Json -Depth 6
function Confirm-A05WriteDenied([string]$label) {
    $writeHeaders=$headers.Clone()
    $writeHeaders['Idempotency-Key']=[guid]::NewGuid().ToString()
    $r=Invoke-RestMethod "$api/api/admin/stocktake/report" -Body $report -Method Post -Headers $writeHeaders -ContentType 'application/json;charset=utf-8' -NoProxy -SkipHttpErrorCheck -MaximumRedirection 0 -StatusCodeVariable code
    if ($r.success -or $code -notin 401,403) {throw "Unexpected write $label"}
    "$label report HTTP=$code success=$($r.success)" | Add-Content $path
}
$steps=@(
    @('empty data scope',"UPDATE base_role SET DataScope=99 WHERE Id=$role AND DataScope=3","UPDATE base_role SET DataScope=3 WHERE Id=$role AND DataScope=99"),
    @('old page after org change',"UPDATE base_user SET OrgId=$orgB WHERE Id=$user AND OrgId=$orgA","UPDATE base_user SET OrgId=$orgA WHERE Id=$user AND OrgId=$orgB"),
    @('inactive user',"UPDATE base_user SET Enabled=0 WHERE Id=$user AND Enabled=1","UPDATE base_user SET Enabled=1 WHERE Id=$user AND Enabled=0"),
    @('revoked role',"UPDATE base_role SET IsDeleted=1 WHERE Id=$role AND IsDeleted=0","UPDATE base_role SET IsDeleted=0 WHERE Id=$role AND IsDeleted=1"),
    @('function removed',"UPDATE base_role_permission SET PermissionId=850800000000000099 WHERE RoleId=$role AND PermissionId=850800000000000006","UPDATE base_role_permission SET PermissionId=850800000000000006 WHERE RoleId=$role AND PermissionId=850800000000000099")
)
foreach($step in $steps) {
    $changed=$false
    try {
        $changed=(Invoke-A05Sql ($step[1]+'; SELECT ROW_COUNT();')) -eq '1'
        if (!$changed) { throw 'Fixture grant mismatch' }
        if ($step[0] -ne 'function removed') { Test-A05Page $step[0] $false }
        Confirm-A05WriteDenied $step[0]
    } finally {
        if ($changed -and (Invoke-A05Sql ($step[2]+'; SELECT ROW_COUNT();')) -ne '1') {throw 'Cannot restore lab grant'}
    }
}
$after=Test-A05Page 'restored' $true
if (($after|Where-Object id -eq $target.id).version -ne $target.version) {throw 'Rejected write persisted'}
'PASS 5 revocations, 9 denials, same session restored, revision unchanged' | Add-Content $path
Get-Content $path
