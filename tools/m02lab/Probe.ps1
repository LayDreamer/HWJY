#requires -Version 7.5
# Synthetic second organisation only. Never grant or change any rights for the first organisation.
function Write-M02Proof([string]$Line) {
    Write-Host $Line
    Add-Content -LiteralPath "$lab/probe.txt" -Value $Line -Encoding utf8
}
function Invoke-M02Check([string]$Sql) {
    Invoke-M02Sql "USE hwjy_m02_main; $Sql"
}
function Confirm-M02Result([bool]$Condition,[string]$Stage) {
    if (!$Condition) {throw "Failed $Stage"}
}
function Get-M02Auth([ValidateSet('foreignorg','m02probe')][string]$User) {
    $body=@{userName=$User;password=(Read-M02Key $User)} | ConvertTo-Json
    $login=Invoke-RestMethod "$endpoint/api/admin/auth/login" -Method Post -Body $body -ContentType application/json -NoProxy -SkipHttpErrorCheck
    if (!$login.data.accessToken) {throw "Synthetic operator login rejected $($login.code)"}
    "Bearer "+$login.data.accessToken
}
function Invoke-M02Request([string]$Route,$Body=$null,[string]$Auth=$editor,[string]$Key=([guid]::NewGuid().ToString()),[string]$Reject='') {
    $trace=$tracePrefix+[guid]::NewGuid().ToString('N')
    $headers=@{Authorization=$Auth;'Idempotency-Key'=$Key;'X-Trace-Id'=$trace}
    $opts=@{Uri="$endpoint/api/admin/campaign-design/$Route";Headers=$headers;NoProxy=$true;SkipHttpErrorCheck=$true;TimeoutSec=15}
    if ($null -ne $Body) {
        $opts.Method='Post'
        $opts.ContentType='application/json; charset=utf-8'
        $opts.Body=$Body | ConvertTo-Json -Depth 18 -Compress
    }
    $response=Invoke-WebRequest @opts
    $result=$response.Content | ConvertFrom-Json -AsHashtable -DateKind String
    if ($Reject) {
        if ($result.success -or $result.code -notmatch $Reject -or $response.StatusCode -ge 500) {
            throw "$Route expected denial $Reject, received status=$($response.StatusCode) code=$($result.code)"
        }
    } elseif (!$result.success -or $response.StatusCode -ne 200) {
        throw "$Route status=$($response.StatusCode) code=$($result.code)"
    }
    $proofs.Add([pscustomobject]@{trace=$trace;route=$Route;ok=[int]$result.success})
    if ($Reject) {return $result.code}
    return $result.data
}
function Get-M02Ledger {
    Invoke-M02Check "SELECT CONCAT((SELECT COUNT(*) FROM mkt_cd_head WHERE OrgId=730602000000002),'/',(SELECT COUNT(*) FROM mkt_cd_revision r JOIN mkt_cd_head h ON h.Id=r.DesignId WHERE h.OrgId=730602000000002),'/',(SELECT COUNT(*) FROM mkt_cd_receipt WHERE OrgId=730602000000002),'/',(SELECT COUNT(*) FROM mkt_cd_access WHERE ActorId=730602000000024),'/',(SELECT COUNT(*) FROM mkt_cd_grant WHERE GrantedBy=730602000000024));"
}
function Test-M02Probe {
    $endpoint="http://127.0.0.1:$($state.api)"
    $suffix=[guid]::NewGuid().ToString('N').Substring(0,8)
    $tracePrefix="M02P$suffix"
    $proofs=[Collections.Generic.List[object]]::new()
    $org='730602000000002'
    $access='^(M02\.Scope|P0\.Forbidden|P0\.Unauthorized|M02\.Expired)$'
    $before=Invoke-M02Check @"
SELECT COUNT(*) FROM base_user u JOIN base_user_org o ON o.UserId=u.Id AND u.OrgId=o.OrgId
 JOIN base_user_role ur ON ur.UserId=u.Id JOIN base_role r ON ur.RoleId=r.Id
 JOIN base_role_permission p ON p.RoleId=r.Id
WHERE u.Id=730602000000024 AND u.OrgId=730602000000002 AND u.TenantId IS NULL AND u.UserName='foreignorg' AND u.Enabled=1
 AND r.Id=730602000000014 AND r.DataScope=3 AND p.Id=726129602000424 AND p.PermissionId=726129602000024;
"@
    Confirm-M02Result ($before -eq '1') 'exclusive role fixture'
    if (!(Test-Path "$lab/m02probe.key")) {[IO.File]::WriteAllText("$lab/m02probe.key",[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24)))}
    Write-M02Proof "run $suffix UTC=$([datetime]::UtcNow.ToString('s'))"
    $prepared=$false
    try {
        Invoke-M02Runner PrepareProbe
        $prepared=$true
        $editor=Get-M02Auth foreignorg
        $auditor=Get-M02Auth m02probe
        $scope=Invoke-M02Request scope
        Confirm-M02Result ($scope.orgId -eq $org -and $scope.userId -eq '730602000000024' -and 'edit' -in $scope.permissions -and 'review' -notin $scope.permissions) 'editor scope'
        $role=Invoke-M02Request scope -Auth $auditor
        Confirm-M02Result ($role.orgId -eq $org -and 'review' -in $role.permissions -and 'edit' -notin $role.permissions) 'reviewer scope'
        $config=$scope.examples.cash
        Confirm-M02Result ($config.participationLimit -eq 1) 'limit fixture'
        $key=[guid]::NewGuid().ToString()
        $request=@{expectedOrgId=$org;action='create';kind='template';name="invalid#$suffix";config=$config}
        $base=Get-M02Ledger
        $null=Invoke-M02Request edit $request -Key $key -Reject '^M02\.Invalid$'
        Confirm-M02Result ((Get-M02Ledger) -eq $base) 'post-insert rollback'
        $request.name="乙组演练模板 $suffix"
        $template=Invoke-M02Request edit $request -Key $key
        Write-M02Proof "PASS invalid name after receipt and head insert rolled back. Counts unchanged ($base). Reusing key with corrected content succeeded."
        $pending=Invoke-M02Request edit @{expectedOrgId=$org;action='submit';id=$template.id;revision=$template.revision}
        $approved=Invoke-M02Request review @{expectedOrgId=$org;action='approve';id=$template.id;revision=$pending.revision} -Auth $auditor
        $campaign=Invoke-M02Request edit @{expectedOrgId=$org;action='copy';kind='campaign';id=$template.id;revision=$approved.revision;name="乙组独立活动 $suffix"}
        $id=$campaign.id
        Confirm-M02Result ($id -cmatch '^[1-9][0-9]{0,18}$') 'synthetic campaign id'
        $saved=Invoke-M02Request edit @{expectedOrgId=$org;action='save';id=$id;revision=$campaign.revision;name="历史次数演练 $suffix";config=$config}
        $sent=Invoke-M02Request edit @{expectedOrgId=$org;action='submit';id=$id;revision=$saved.revision}
        $accepted=Invoke-M02Request review @{expectedOrgId=$org;action='approve';id=$id;revision=$sent.revision} -Auth $auditor
        Confirm-M02Result ($accepted.revision -eq 4) 'approved activity'
        $changed=Invoke-M02Check "UPDATE mkt_cd_head SET UsedCount=1 WHERE Id=$id AND OrgId=730602000000002 AND OwnerId=730602000000024 AND Revision=4 AND Kind='campaign' AND UsedCount=0; SELECT ROW_COUNT();"
        Confirm-M02Result ($changed -eq '1') 'isolated history injection'
        $revision=Invoke-M02Request edit @{expectedOrgId=$org;action='revise';id=$id;revision=$accepted.revision}
        $detail=Invoke-M02Request detail @{expectedOrgId=$org;id=$id}
        Confirm-M02Result ($detail.used -eq 1 -and $detail.history.Count -eq 5 -and $detail.status -eq 'draft') 'history carried'
        $check=Invoke-M02Request trial @{expectedOrgId=$org;id=$id;revision=$revision.revision;config=$config}
        Confirm-M02Result (!$check.valid -and $check.budget.used -eq 1 -and 'HISTORY_USED' -in $check.issues.code) 'trial carried'
        $base=Get-M02Ledger
        $null=Invoke-M02Request edit @{expectedOrgId=$org;action='submit';id=$id;revision=$revision.revision} -Reject '^M02\.Invalid$'
        Confirm-M02Result ((Get-M02Ledger) -eq $base) 'submit rejected without receipt'
        Write-M02Proof 'PASS approved synthetic campaign injected UsedCount=1. Revision 4 to 5 retained usage, trial HISTORY_USED, submit rejected and unchanged.'
        $preview=@{expectedOrgId=$org;id=$id;revision=$revision.revision;sample='old'}
        $base=Get-M02Ledger
        foreach ($n in 1..2) {
            $scan=Invoke-M02Request preview $preview
            Confirm-M02Result (!$scan.trial.valid -and $scan.trial.groups[0].status -eq 'excluded' -and 'HISTORY_USED' -in $scan.trial.issues.code) 'used excluded'
        }
        $after=Get-M02Ledger
        $expected=$base.Split('/')
        $expected[3]=[int]$expected[3]+2
        Confirm-M02Result ($after -eq ($expected -join '/')) 'only preview audit changed'
        Write-M02Proof "PASS two old-batch simulations excluded. Head/revision/receipt/access/grant $base to $after. No other M02 row counts changed."
        $old=@{expectedOrgId=$org;action='save';id=$id;revision=$revision.revision;name="旧页面 $suffix";config=$config}
        $cases=@(
            @('edit permission revoked','UPDATE base_role_permission SET PermissionId=730602000004242 WHERE RoleId=730602000000014 AND Id=726129602000424 AND PermissionId=726129602000024',
                'UPDATE base_role_permission SET PermissionId=726129602000024 WHERE RoleId=730602000000014 AND Id=726129602000424 AND PermissionId=730602000004242'),
            @('custom scope without grants','UPDATE base_role SET DataScope=5 WHERE Id=730602000000014 AND DataScope=3',
                'UPDATE base_role SET DataScope=3 WHERE Id=730602000000014 AND DataScope=5'),
            @('disabled operator','UPDATE base_user SET Enabled=0 WHERE Id=730602000000024 AND Enabled=1',
                'UPDATE base_user SET Enabled=1 WHERE Id=730602000000024 AND Enabled=0'),
            @('subject mismatch','UPDATE base_user SET TenantId=730602 WHERE Id=730602000000024 AND TenantId IS NULL',
                'UPDATE base_user SET TenantId=NULL WHERE Id=730602000000024 AND TenantId=730602'),
            @('primary organisation changed','UPDATE base_user u JOIN base_user_org o ON o.UserId=u.Id SET u.OrgId=730602000000003,o.OrgId=730602000000003 WHERE u.Id=730602000000024 AND u.OrgId=730602000000002 AND o.OrgId=u.OrgId',
                'UPDATE base_user u JOIN base_user_org o ON o.UserId=u.Id SET u.OrgId=730602000000002,o.OrgId=730602000000002 WHERE u.Id=730602000000024 AND u.OrgId=730602000000003 AND o.OrgId=u.OrgId')
        )
        foreach ($case in $cases) {
            $changed=Invoke-M02Check "$($case[1]); SELECT ROW_COUNT();"
            try {
                Confirm-M02Result ([int]$changed -gt 0) 'controlled permission change'
                $editCode=Invoke-M02Request edit $old -Reject $access
                $scanCode=Invoke-M02Request preview $preview -Reject $access
                Confirm-M02Result ((Get-M02Ledger) -eq $after) 'no stale-session mutations'
                Write-M02Proof "PASS $($case[0]), old session edit=$editCode preview=$scanCode. No receipt or preview access added."
            } finally {
                $restored=Invoke-M02Check "$($case[2]); SELECT ROW_COUNT();"
                Confirm-M02Result ($restored -eq $changed) 'restored original grant'
            }
        }
        $listed=Invoke-M02Request list @{expectedOrgId=$org;keyword=$id;page=1;size=10}
        Confirm-M02Result ($listed.total -eq 1 -and $listed.items[0].revision -eq 5) 'restored list and version'
        $logs=@(Invoke-M02Sql "SELECT CONCAT(SUBSTRING_INDEX(SUBSTRING_INDEX(Msg,' ',1),'=',-1),'/',SUBSTRING_INDEX(ApiPath,'/',-1),'/',CAST(Status AS UNSIGNED)) FROM hwjy_m02_log.base_operation_log WHERE Msg LIKE 'trace=$tracePrefix%' AND Params IS NULL AND Result IS NULL")
        foreach ($entry in $proofs) {
            Confirm-M02Result ("$($entry.trace)/$($entry.route)/$($entry.ok)" -in $logs) "trace status for $($entry.route)"
        }
        Confirm-M02Result ($logs.Count -eq $proofs.Count) 'exact per-request trace reconciliation'
        Write-M02Proof "PASS $($proofs.Count) API calls reconciled individually to operation log by trace, route and success. No params or results."
    } finally {
        if ($prepared) {
            $rest=Invoke-M02Check @"
START TRANSACTION;
UPDATE base_user SET Enabled=0 WHERE Id=730602000000025 AND UserName='m02probe' AND OrgId=730602000000002;
DELETE FROM base_user_role WHERE Id=730602000000025 AND UserId=730602000000025 AND RoleId=730602000000015;
DELETE FROM base_role_permission WHERE RoleId=730602000000015 AND Id=150000000000000+PermissionId;
COMMIT;
SELECT CONCAT((SELECT COUNT(*) FROM base_user WHERE Id=730602000000025 AND Enabled=0),'/',(SELECT COUNT(*) FROM base_user_role WHERE UserId=730602000000025),'/',(SELECT COUNT(*) FROM base_role_permission WHERE RoleId=730602000000015));
"@
            Confirm-M02Result ($rest -eq '1/0/0') 'temporary reviewer disabled and rights removed'
            Write-M02Proof 'PASS temporary reviewer disabled and all temporary grants removed.'
        }
    }
}
