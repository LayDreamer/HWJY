# SQL probes are metadata-only, zero-row operations or explicitly rolled back.
function Test-A04Runtime([ValidateSet('app','log')][string]$role,[string]$query,[switch]$Deny) {
    if (!$script:verified) {throw 'A04 identity required'}
    $schema=if ($role -eq 'app') {'hwjy_a04_main'} else {'hwjy_a04_log'}
    $previous=$env:MYSQL_PWD
    try {
        $env:MYSQL_PWD=Get-A04Secret $role
        $result=$query | & docker --context desktop-linux exec -i -e MYSQL_PWD $state.id mysql --protocol=tcp --host=127.0.0.1 --ssl-mode=REQUIRED --batch --skip-column-names -u "hwjy_a04_$role" $schema 2>&1
        if ($Deny) {
            if (!$LASTEXITCODE -or ($result -join ' ') -notmatch 'ERROR (1044|1142|1143) ') {throw "Unexpected $role grant"}
        } elseif ($LASTEXITCODE) {
            $code=[regex]::Match(($result -join ' '),'ERROR \d+ \(\w+\)( at line \d+)?').Value
            throw "Missing $role grant $code"
        }
    } finally {$env:MYSQL_PWD=$previous}
}
Test-A04Runtime app 'START TRANSACTION; SELECT role_id FROM std_ur_scope ORDER BY org_id,role_id LIMIT 1 FOR UPDATE; UPDATE std_ur_line SET revision=revision,state=state,reason=reason,current_result=current_result WHERE FALSE; ROLLBACK;'
Test-A04Runtime log 'SELECT COUNT(*) FROM base_login_log; SELECT COUNT(*) FROM base_operation_log;'
foreach ($blocked in @(
    'UPDATE std_ur_line SET original=original WHERE FALSE',
    'UPDATE std_ur_event SET action_name=action_name WHERE FALSE',
    'DELETE FROM std_ur_event WHERE FALSE',
    'UPDATE std_ur_command SET digest=digest WHERE FALSE',
    'DELETE FROM std_ur_command WHERE FALSE',
    'DELETE FROM std_ur_line WHERE FALSE',
    'UPDATE base_user SET Enabled=Enabled WHERE FALSE',
    'UPDATE std_ur_scope SET role_id=role_id WHERE FALSE',
    'SELECT Id FROM hwjy_a04_log.base_login_log LIMIT 0',
    'CREATE TEMPORARY TABLE a04_forbidden(k INT)'
)) {Test-A04Runtime app $blocked -Deny}
foreach ($blocked in @(
    'UPDATE base_login_log SET Status=Status WHERE FALSE',
    'DELETE FROM base_operation_log WHERE FALSE',
    'SELECT Id FROM hwjy_a04_main.base_user LIMIT 0',
    'CREATE TEMPORARY TABLE a04_forbidden(k INT)'
)) {Test-A04Runtime log $blocked -Deny}
Write-A04Proof 'runtime permissions verified: scope lock, mutable line columns, log read, 10 app and 4 log denial checks'
