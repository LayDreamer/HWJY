. "$PSScriptRoot/../deploy/dev/common.ps1"
function Set-TrialDatabases($proof) {
    $schemas=[ordered]@{
        ADMINCORE_T4_MYSQL='admincore_p0_t4_acceptance'
        ADMINCORE_HOST_MYSQL='admincore_host'
        ADMINCORE_HOST_MYSQL_LOG='admincore_log'
        ADMINCORE_ACCEPTANCE_MYSQL='admincore_acceptance'
    }
    $password=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    $sql="CREATE USER 'admincore_acceptance'@'%' IDENTIFIED BY '$password';"
    foreach ($entry in $schemas.GetEnumerator()) {
        $grantName=$entry.Value.Replace('_','\_')
        $sql+="CREATE DATABASE $($entry.Value) CHARACTER SET utf8mb4; GRANT ALL PRIVILEGES ON ``$grantName``.* TO 'admincore_acceptance'@'%';"
        [Environment]::SetEnvironmentVariable($entry.Key,"Server=127.0.0.1;Port=$($proof.port);Database=$($entry.Value);User ID=admincore_acceptance;Password=$password;SslMode=Required;AllowPublicKeyRetrieval=true",'Process')
    }
    try { Read-Db $proof.id $sql 2>$null } catch { throw '隔离库授权失败' }
    $env:ADMINCORE_ACCEPTANCE_SERVER_UUID=$proof.serverUuid
    $env:ADMINCORE_ACCEPTANCE_DATA_DIRECTORY=$proof.dataDirectory
    $env:ADMINCORE_ACCEPTANCE_INSTANCE_STATE="$root/artifacts/quality/$($proof.project).json"
    New-Item -Force -ItemType Directory "$root/artifacts/quality" | Out-Null
    $proof | ConvertTo-Json | Set-Content $env:ADMINCORE_ACCEPTANCE_INSTANCE_STATE
    Write-Host "MySQL proof $($proof.project) id=$($proof.id) uuid=$($proof.serverUuid) 127.0.0.1:$($proof.port)"
}
