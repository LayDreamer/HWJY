# Exercise a clean dual schema with isolated keys, no development writes.
. "$PSScriptRoot/common.ps1"
dotnet build tools/Hwjy.Init -c Release
$proof=Start-Trial 33307
try {
    $proof | Format-List
    Initialize-Local $proof $env:TEST_SECRETS
    $check="SELECT SHA2(Password,256) FROM admincore_host.base_user WHERE UserName='admin';"
    $before=Read-Db $proof.id $check
    dotnet tools/Hwjy.Init/bin/Release/net10.0/Hwjy.Init.dll $proof.serverUuid $env:TEST_SECRETS 127.0.0.1 33307 --permissions
    if (!$before -or $before -ne (Read-Db $proof.id $check)) {throw '重复初始化改变了管理员凭据'}
    Write-Host '管理员密码摘要未改变'
    Read-Db $proof.id "select Version,Status from admincore_host.p0_schema_migration;select Version,Status from admincore_host_log.p0_schema_migration"
} finally { Stop-Trial $proof }
