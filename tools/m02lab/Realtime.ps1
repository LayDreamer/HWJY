#requires -Version 7.5
param([switch]$EnableLocal)
$ErrorActionPreference='Stop'
if (!$EnableLocal) { throw 'Explicit local consent required' }
. ./tools/m02lab/Lab.ps1 -Action Check -EnableLocal
. ./tools/m02lab/Host.ps1
$null=Confirm-M02Api
$endpoint="http://127.0.0.1:$($state.api)"
$prefix='/api/admin/campaign-design/'
$org='730602000000001'
$proof=[Collections.Generic.List[object]]::new()
function Add-Evidence([string]$Test,[bool]$Ok,$Details) {
    $proof.Add([ordered]@{test=$Test;pass=$Ok;actual=$Details})
    Write-Host ("{0} {1} {2}" -f $(if($Ok){'PASS'}else{'FAIL'}),$Test,($Details|ConvertTo-Json -Depth 5 -Compress))
}
function Get-SyntheticLogin([string]$Who) {
    $body=@{userName=$Who;password=Read-M02Key $Who} | ConvertTo-Json
    $res=Invoke-RestMethod -Method Post -Uri "$endpoint/api/admin/auth/login" -ContentType application/json -Body $body -NoProxy -MaximumRedirection 0
    if (!$res.data.accessToken){throw 'Synthetic login failed'}
    "Bearer "+$res.data.accessToken
}
function Invoke-M02Case([string]$Action,$Body=$null,$Auth=$owner,[string]$Key=([guid]::NewGuid().ToString())) {
    $h=@{}
    if ($Auth) {$h.Authorization=$Auth}
    if ($Key) {$h['Idempotency-Key']=$Key}
    $opts=@{Uri="$endpoint$prefix$Action";Headers=$h;NoProxy=$true;MaximumRedirection=0;SkipHttpErrorCheck=$true;TimeoutSec=12}
    if ($Body) {
        $opts.Method='Post'
        $opts.ContentType='application/json; charset=utf-8'
        $opts.Body=(@{expectedOrgId=$org}+$Body)|ConvertTo-Json -Depth 20 -Compress
    }
    $resp=Invoke-WebRequest @opts
    $j=$resp.Content|ConvertFrom-Json -AsHashtable -DateKind String
    @{http=[int]$resp.StatusCode;success=[bool]$j.success;code=$j.code;traceId=[bool]$j.traceId;header=[bool]$resp.Headers['X-Trace-Id'];value=$j.data}
}
$owner=Get-SyntheticLogin owner
$viewer=Get-SyntheticLogin viewer
$reviewer=Get-SyntheticLogin reviewer
$scope=(Invoke-M02Case scope).value
$config=$scope.examples.cash
if ($scope.orgId -ne $org -or $scope.userId -ne '730602000000021' -or !$config) {throw 'Unexpected identity'}
$spec=Invoke-RestMethod "$endpoint/doc/admin/swagger/admin/swagger.json" -NoProxy -MaximumRedirection 0
foreach($op in 'edit','review','authorize') {
    $doc=$spec.paths."$prefix$op".post
    $k=@($doc.parameters|Where-Object { $_.in -eq 'header' -and $_.name -eq 'Idempotency-Key' -and $_.required -and $_.schema.format -eq 'uuid' })
    Add-Evidence "$op runtime OpenAPI key + errors" ($k.Count -eq 1 -and $doc.responses.'403' -and $doc.responses.'401') @{requiredUuid=$k.Count;statuses=@($doc.responses.psobject.Properties.Name)}
}
$inputData=@{action='create';name='授权实时核对';kind='template';config=$config}
$receipt=(Invoke-M02Case edit $inputData).value
if (!$receipt.id) {throw 'Missing receipt'}
$reference=@{id=$receipt.id;revision=$receipt.revision}
$grant=$reference+@{action='grant';userId='730602000000023';until=[DateTime]::UtcNow.AddMinutes(3).ToString('o')}
$approve=$reference+@{action='approve'}
foreach($case in @(@('edit',$inputData,$owner),@('review',$approve,$reviewer),@('authorize',$grant,$owner))) {
    foreach($key in '','invalid') {
        $r=Invoke-M02Case $case[0] $case[1] $case[2] $key
        $r.Remove('value')
        Add-Evidence "$($case[0]) $(if($key){'malformed'}else{'missing'}) key" (!$r.success -and $r.code -eq 'M02.Key' -and $r.traceId) $r
    }
}
foreach($case in @(@('type','preview',@{revision='bad';id=$receipt.id},$viewer),@('denied','edit',$inputData,$viewer),@('anon','scope',$null,$null))) {
    $r=Invoke-M02Case $case[1] $case[2] $case[3]
    $r.Remove('value')
    Add-Evidence "$($case[0]) error" (!$r.success -and $r.code -and $r.traceId -and $r.http -lt 500) $r
}
$risk=$config.Clone()
$risk['participationLimit']=3
$risk['winLimit']=2
$risk['claimLimit']=1
$risk['start']=$risk['claimStart']=$risk['redeemStart']='2026-12-29 08:00:00'
$risk['end']=$risk['claimEnd']='2026-12-29 20:00:00'
$t=(Invoke-M02Case trial @{config=$risk}).value
Add-Evidence '3/2/1 same-day liability' (!$t.valid -and 'CLAIM_CAPACITY' -in $t.issues.code) @{valid=$t.valid;codes=@($t.issues.code)}
Add-Evidence 'pool slots distinct from items and guarantee' ($t.budget.poolSlots -eq 1000 -and $null -eq $t.budget.distinctItems -and $t.budget.guaranteedCount -eq 0) @{poolSlots=$t.budget.poolSlots;distinctItems=$t.budget.distinctItems;guaranteedCount=$t.budget.guaranteedCount}
if (!(Invoke-M02Case authorize $grant).success) {throw 'Missing synthetic grant'}
function Test-Visibility([string]$Case,[bool]$Visible) {
    $list=Invoke-M02Case inbox @{ } $viewer
    $preview=Invoke-M02Case preview $reference $viewer
    $listed=@($list.value|Where-Object { $_.id -eq $receipt.id })
    Add-Evidence "$Case inbox + preview" (($listed.Count -eq [int]$Visible) -and $Visible -eq $preview.success -and $list.http -lt 500 -and $preview.http -lt 500) @{inbox=$listed.Count;preview=$preview.success;inboxCode=$list.code;previewCode=$preview.code}
    if ($Case -eq 'granted') {
        $row=$listed[0]
        $fields=@($row.Keys|Sort-Object)
        Add-Evidence 'recipient inbox minimal' (($fields -join ',') -eq 'enabled,id,kind,name,revision,status,until') $fields
        $v=$preview.value
        Add-Evidence 'recipient preview minimal' (!$v.config.Contains('account') -and !$v.trial.Contains('budget') -and !$v.config.pools[0].prizes[0].Contains('value')) @{account=$v.config.Contains('account');budget=$v.trial.Contains('budget');weights=$v.config.pools[0].prizes[0].Contains('value')}
    }
}
Test-Visibility granted $true
foreach ($case in @(@('owner edit',11,24),@('owner scope',11,20),@('owner authorize',11,26),@('viewer preview',13,27),@('viewer inbox',13,28),@('viewer scope',13,20))) {
    $role=730602000000000L+$case[1]
    $permission=726129602000000L+$case[2]
    $row=($case[1]-10)*100L+$permission
    $where="RoleId=$role AND Id=$row"
    $changed=Invoke-M02Sql "UPDATE hwjy_m02_main.base_role_permission SET PermissionId=730602000004242 WHERE $where AND PermissionId=$permission; SELECT ROW_COUNT();"
    if ($changed -ne '1') {throw 'Unexpected synthetic permission'}
    try {Test-Visibility $case[0] $false} finally {
        $restored=Invoke-M02Sql "UPDATE hwjy_m02_main.base_role_permission SET PermissionId=$permission WHERE $where AND PermissionId=730602000004242; SELECT ROW_COUNT();"
        if ($restored -ne '1') {throw 'Synthetic permission not restored'}
    }
    Test-Visibility "restored $($case[0])" $true
}
if (!(Invoke-M02Case authorize ($reference+@{action='revoke';userId=$grant.userId})).success) {throw 'Revoke failed'}
Test-Visibility revoked $false
$grant.until=[DateTime]::UtcNow.AddSeconds(2).ToString('o')
if (!(Invoke-M02Case authorize $grant).success) {throw 'Short grant failed'}
Start-Sleep -Seconds 3
Test-Visibility expired $false
$grant.until=[DateTime]::UtcNow.AddMinutes(2).ToString('o')
if (!(Invoke-M02Case authorize $grant).success) {throw 'Version grant failed'}
if (!(Invoke-M02Case edit ($reference+@{action='save';name='新版本';config=$config})).success) {throw 'Version change failed'}
Test-Visibility superseded $false
$proof|ConvertTo-Json -Depth 8|Set-Content -Encoding utf8NoBOM "../Checks/realtime-after.json"
if ($proof | Where-Object { !$_.pass }) {throw 'One or more M02 checks failed'}
