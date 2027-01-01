# Sourced only after verification of all three containers.
function Initialize-Targets {
    if (!(Test-Path "$homeDir/reviewer.key")) {
        [IO.File]::WriteAllText("$homeDir/reviewer.key",[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24)))
    }
    foreach ($server in 'ods','main') {
        if (!$state[$server].created) {
            if ((Invoke-LocalSql $server "SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name NOT IN ('mysql','sys','information_schema','performance_schema')") -ne '0') { throw 'Existing target' }
            if ($server -eq 'ods') {
                Invoke-LocalSql ods @"
CREATE DATABASE hwjy_g1_capture CHARACTER SET utf8mb4 COLLATE utf8mb4_bin;
$(New-LocalAccount g1_migrate)
$(New-LocalAccount g1_product_agent)
$(New-LocalAccount g1_activity_agent)
$(New-LocalAccount g1_center)
$(New-LocalAccount g1_work)
$(New-LocalAccount g1_ods_query)
CREATE USER 'g1_def'@'%' ACCOUNT LOCK;
GRANT SELECT, INSERT, UPDATE, EXECUTE ON ``hwjy\_g1\_capture``.* TO 'g1_def'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE, CREATE, ALTER, DROP, INDEX, CREATE VIEW, SHOW VIEW, CREATE ROUTINE, ALTER ROUTINE, EXECUTE ON ``hwjy\_g1\_capture``.* TO 'g1_migrate'@'%';
"@
            } else {
                Invoke-LocalSql main @"
CREATE DATABASE hwjy_g1_main CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin;
CREATE DATABASE hwjy_g1_log CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin;
$(New-LocalAccount g1_migrate)
$(New-LocalAccount g1_govern)
$(New-LocalAccount g1_query)
$(New-LocalAccount g1_log)
$(New-LocalAccount g1_app)
GRANT SELECT, INSERT, UPDATE, DELETE, CREATE, ALTER, DROP, INDEX, REFERENCES ON ``hwjy\_g1\_main``.* TO 'g1_migrate'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE, CREATE, ALTER, DROP, INDEX ON ``hwjy\_g1\_log``.* TO 'g1_migrate'@'%';
GRANT SELECT, INSERT ON ``hwjy\_g1\_log``.* TO 'g1_log'@'%';
"@
            }
            $state[$server].created=$true
            Save-LocalState
        }
    }
    if ($Lab) {
        foreach ($key in 'g1_synthetic_agent','g1_synthetic_read') {
            if (!(Test-Path "$homeDir/$key.key")) {
                [IO.File]::WriteAllText("$homeDir/$key.key",[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24)))
            }
        }
        if (!$state.source.synthetic) {
            if ((Invoke-LocalSql source "SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name='hwjy_g1_synthetic'") -ne '0') {
                throw 'Unverified synthetic schema'
            }
            Invoke-LocalSql source (Get-Content database/mysql/experiments/collection/access/lab-synthetic.sql -Raw)
            Invoke-LocalSql source "$(New-LocalAccount g1_synthetic_read) GRANT SELECT ON hwjy_g1_synthetic.Product TO 'g1_synthetic_read'@'%';"
            $state.source.synthetic=$true
            Save-LocalState
        }
        if (!$state.ods.synthetic) {
            Invoke-LocalSql ods (New-LocalAccount g1_synthetic_agent)
            $state.ods.synthetic=$true
            Save-LocalState
        }
        if ((Invoke-LocalSql source 'SELECT COUNT(*) FROM hwjy_g1_synthetic.Product WHERE company_id=7307' g1_synthetic_read) -ne '1000') {
            throw 'Lab fixture count'
        }
    }
    if ($Lab -and !$state.source.mutations) {
        Invoke-LocalSql source @"
$(New-LocalAccount g1_test)
GRANT SELECT, INSERT, UPDATE, DELETE ON hwjy_ndb_product_mock_v1.Product TO 'g1_test'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON ``hw\_ndb\_mock\_a15\_v1``.* TO 'g1_test'@'%';
"@
        $state.source.mutations=$true
        Save-LocalState
    }
}
function Grant-Runtime {
    $sql = "GRANT EXECUTE ON PROCEDURE hwjy_g1_capture.sp_nd_schedule TO 'g1_center'@'%';"
    $agents=@('g1_product_agent','g1_activity_agent')
    if ($Lab) { $agents+='g1_synthetic_agent' }
    foreach ($a in $agents) {
        foreach ($proc in 'claim','stage','renew','publish','fail') {
            $sql += "GRANT EXECUTE ON PROCEDURE hwjy_g1_capture.sp_nd_$proc TO '$a'@'%';"
        }
    }
    foreach ($table in 'v_nd_history','int_run','int_source_object','ods_batch','int_checkpoint','int_projection_work') {
        $sql += "GRANT SELECT ON hwjy_g1_capture.$table TO 'g1_work'@'%','g1_ods_query'@'%';"
    }
    $sql += "GRANT INSERT, UPDATE (state,attempt_no,holder_id,fencing_token,lease_until,confirmed_at) ON hwjy_g1_capture.int_projection_work TO 'g1_work'@'%';"
    Invoke-LocalSql ods $sql
    $sql = ''
    $platform = Invoke-LocalSql main "SELECT table_name FROM information_schema.tables WHERE table_schema='hwjy_g1_main' AND table_name REGEXP '^(base_|pub_g0_|fs_)';"
    foreach ($table in $platform) {
        if ($table -cnotmatch '^[A-Za-z0-9_]+$') { throw 'Table name' }
        $sql += "GRANT SELECT, INSERT, UPDATE, DELETE ON hwjy_g1_main.$table TO 'g1_app'@'%';"
    }
    foreach ($table in 'mdm_product','mdm_product_mapping','mdm_mapping_revision','dq_issue','pub_worker_lease','std_projection_applied') {
        $sql += "GRANT SELECT ON hwjy_g1_main.$table TO 'g1_query'@'%','g1_govern'@'%';"
        if ($table -ne 'pub_worker_lease') { $sql += "GRANT INSERT ON hwjy_g1_main.$table TO 'g1_govern'@'%';" }
    }
    $sql += "GRANT UPDATE (valid_to) ON hwjy_g1_main.mdm_product_mapping TO 'g1_govern'@'%';"
    $sql += "GRANT UPDATE ON hwjy_g1_main.pub_worker_lease TO 'g1_govern'@'%';"
    $sql += "GRANT UPDATE (state,owner_id,handled_by,reviewer_id,resolution_code,evidence_ref,handled_at,resolved_at,handle_key,review_key,review_ref) ON hwjy_g1_main.dq_issue TO 'g1_govern'@'%';"
    foreach ($account in @('g1_query','g1_govern')) {
        if ((Invoke-LocalSql main "SELECT COUNT(*) FROM information_schema.table_privileges WHERE TABLE_SCHEMA='hwjy_g1_main' AND TABLE_NAME='base_user' AND GRANTEE=CONCAT(QUOTE('$account'),'@',QUOTE('%')) AND PRIVILEGE_TYPE='SELECT'") -ne '0') {
            $sql += "REVOKE SELECT ON hwjy_g1_main.base_user FROM '$account'@'%';"
        }
    }
    $sql += "GRANT SELECT(Id,UserName,OrgId,TenantId,Enabled,IsDeleted) ON hwjy_g1_main.base_user TO 'g1_query'@'%','g1_govern'@'%';"
    foreach ($table in 'base_dict','base_org','base_user_org','base_user_role','base_role','base_role_permission','base_permission','base_permission_api','base_api') {
        $sql += "GRANT SELECT ON hwjy_g1_main.$table TO 'g1_query'@'%','g1_govern'@'%';"
    }
    Invoke-LocalSql main $sql
}
function Set-LocalEnvironment {
    $env:ASPNETCORE_ENVIRONMENT='Development'
    $env:DOTNET_ENVIRONMENT='Development'
    $env:HWJY_G1_LOCAL=$stack
    $env:HWJY_G1_ROOT=$runtime
}
function Invoke-G1([string[]]$Parameters) {
    $bin = if ($r1) {'bin/R1'} else {'bin'}
    & dotnet "tools/Hwjy.G1/$bin/Release/net10.0/Hwjy.G1.dll" @Parameters
    if ($LASTEXITCODE) { throw "G1 command failed: $($Parameters[0])" }
}
function Install-Local {
    Initialize-Targets
    Set-LocalEnvironment
    Invoke-LocalSql ods "GRANT SET_ANY_DEFINER ON *.* TO 'g1_migrate'@'%';"
    try { Invoke-G1 @('init') }
    finally { Invoke-LocalSql ods "REVOKE SET_ANY_DEFINER ON *.* FROM 'g1_migrate'@'%';" }
    Grant-Runtime
}
