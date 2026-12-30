$operations=@{
    Revoke="DELETE FROM ct_main.base_user_role WHERE UserId=73031401 AND RoleId=73031011 AND Id=73031401"
    Restore="INSERT INTO ct_main.base_user_role(Id,UserId,RoleId) VALUES(73031401,73031401,73031011)"
    Switch="UPDATE ct_main.base_user SET OrgId=73031002 WHERE Id=73031401"
    SwitchBack="UPDATE ct_main.base_user SET OrgId=73031001 WHERE Id=73031401"
    Disable="UPDATE ct_main.base_user SET Enabled=0 WHERE Id=73031401"
    Enable="UPDATE ct_main.base_user SET Enabled=1 WHERE Id=73031401"
    Fail="REVOKE INSERT ON ct_main.mkt_ct_event FROM 'ct_app'@'%'"
    Repair="GRANT INSERT ON ct_main.mkt_ct_event TO 'ct_app'@'%'"
}
if($operations.ContainsKey($Action)){Invoke-LabSql $operations[$Action];return}
foreach($name in 'api','web'){
    $info=Get-Content "$lab/$name.pid" -Raw|ConvertFrom-Json
    if((Get-Process -Id $info.pid).StartTime.ToUniversalTime().Ticks.ToString() -ne $info.start -or
       !(Get-NetTCPConnection -OwningProcess $info.pid -State Listen -LocalAddress 127.0.0.1 -LocalPort $info.port)){throw 'App ownership'}
}
$env:NODE_PATH="$env:USERPROFILE/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules"
node tools/CodeTrace/browser.cjs $Action
if ($LASTEXITCODE) {throw "A03 Chrome verification failed at $Action"}
