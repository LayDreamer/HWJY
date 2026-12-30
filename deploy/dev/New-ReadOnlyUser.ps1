#requires -Version 7.4
# Run from Source. Only the registered local Docker instance is eligible.
. "$PSScriptRoot/common.ps1"

function Assert-ReaderGrants([string[]]$Grants) {
    # mysql --batch escapes each backslash in the database patterns.
    $actual = @($Grants | ForEach-Object { $_.Replace('\\', '\') })
    $expected = @(
        'GRANT USAGE ON *.* TO `hwjy_readonly`@`%`'
        'GRANT SELECT ON `admincore\_host`.* TO `hwjy_readonly`@`%`'
        'GRANT SELECT ON `admincore\_host\_log`.* TO `hwjy_readonly`@`%`'
    )
    if ($actual.Count -ne 3 -or (Compare-Object $expected $actual -CaseSensitive)) {
        throw '授权与双库只读范围不符，请手工核对同名账号。'
    }
}

function Test-ReaderLogin($Proof, [string]$Key) {
    $options = [MySqlConnector.MySqlConnectionStringBuilder]::new()
    $options.Server = '127.0.0.1'
    $options.Port = $Proof.port
    $options.UserID = 'hwjy_readonly'
    $options.Password = $Key
    $options.SslMode = 'Required'
    $options.Pooling = $false
    $options.ConnectionTimeout = 5
    $connection = [MySqlConnector.MySqlConnection]::new($options.ConnectionString)
    try {
        $connection.Open()
        $cmd = $connection.CreateCommand()
        $cmd.CommandText = "SELECT CONCAT(@@server_uuid,'|',CURRENT_USER(),'|',CURRENT_ROLE())"
        if ($cmd.ExecuteScalar() -cne "$($Proof.serverUuid)|hwjy_readonly@%|NONE") {
            throw '连接身份或活动角色不符。'
        }
        foreach ($db in 'admincore_host','admincore_host_log') {
            $cmd.CommandText = "SELECT TABLE_NAME FROM information_schema.tables WHERE TABLE_SCHEMA='$db' AND TABLE_TYPE='BASE TABLE' ORDER BY TABLE_NAME LIMIT 1"
            $table = $cmd.ExecuteScalar()
            if (!$table) { throw "未找到可读表 $db" }
            $cmd.CommandText = 'SELECT 1 FROM `{0}`.`{1}` LIMIT 0' -f $db, $table.Replace('`','``')
            [void]$cmd.ExecuteScalar()
        }
    } finally {
        $connection.Dispose()
    }
}

$dir = "$runtime/.secrets"
$file = "$dir/readonly"
if (((Get-Item -Force -LiteralPath $dir).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
    !(Get-Acl -LiteralPath $dir).AreAccessRulesProtected) { throw '凭据目录保护异常。' }
$driver = "$root/tools/Hwjy.Init/bin/Release/net10.0/MySqlConnector.dll"
if (!(Test-Path -LiteralPath $driver)) { dotnet build tools/Hwjy.Init -c Release }
Add-Type -Path $driver

& "$PSScriptRoot/dev.ps1" infra
$dev = Get-DevProof
$id = $dev.id
$databases = @(Read-Db $id "SELECT schema_name FROM information_schema.schemata WHERE schema_name NOT IN ('information_schema','performance_schema','mysql','sys') ORDER BY schema_name")
if (($databases -join ',') -cne 'admincore_host,admincore_host_log') { throw '开发库清单不符，未授权。' }
if ((Read-Db $id "SELECT @@global.partial_revokes=0 AND @@global.mandatory_roles=''") -ne '1') {
    throw '数据库授权模式或强制角色与开发环境不符。'
}
$hosts = @(Read-Db $id "SELECT Host FROM mysql.user WHERE User='hwjy_readonly'")
$new = !$hosts.Count
if ($new) {
    if (Test-Path -LiteralPath $file) { throw '只读凭据已存在但账号不存在，请核对，未覆盖文件。' }
    New-LocalKey $dir readonly
} elseif ($hosts.Count -ne 1 -or $hosts[0] -ne '%' -or !(Test-Path -LiteralPath $file)) {
    throw '已有同名账号，未修改账号和密码。'
}
if ((Get-Item -Force -LiteralPath $file).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw '凭据路径异常。' }
$key = [IO.File]::ReadAllText($file)
if ($key -cnotmatch '\A[0-9a-f]{64}\z') { throw '只读凭据格式异常。' }
if ($new) {
    # Keep the new account locked until both SELECT grants are verified.
    try {
        Read-Db $id "CREATE USER 'hwjy_readonly'@'%' IDENTIFIED BY '$key' ACCOUNT LOCK" 2>$null
        Read-Db $id @'
GRANT SELECT ON `admincore\_host`.* TO 'hwjy_readonly'@'%';
GRANT SELECT ON `admincore\_host\_log`.* TO 'hwjy_readonly'@'%';
'@
    } catch { throw '创建或授权失败，请核对账号状态。未执行解锁。' }
}
Assert-ReaderGrants @(Read-Db $id "SHOW GRANTS FOR 'hwjy_readonly'@'%'")
if ($new) { Read-Db $id "ALTER USER 'hwjy_readonly'@'%' ACCOUNT UNLOCK" }
Test-ReaderLogin $dev $key
Write-Host '已验证 hwjy_readonly 能通过 127.0.0.1:3306 登录，业务库与日志库均只有 SELECT 权限。'
Write-Host "密码文件 $file"
