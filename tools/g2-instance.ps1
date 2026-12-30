# Requires PowerShell 7. Invoke only from a dedicated pwsh process.
. "$PSScriptRoot/docker-mysql.ps1"
function Start-G2Instance {
    # Keep port selection and the actual Docker bind under one local lease.
    $lease=[Threading.Mutex]::new($false,'Local\HWJY-G2-Compose-Bind')
    $held=$false
    try {
        try { $held=$lease.WaitOne(180000) } catch [Threading.AbandonedMutexException] { $held=$true }
        if (!$held) { throw 'Managed MySQL bind is busy' }
        New-G2IsolatedInstance
    } finally {
        if ($held) { $lease.ReleaseMutex() }
        $lease.Dispose()
    }
}
function New-G2IsolatedInstance {
    $project='hwjy-g2-01-'+[guid]::NewGuid().ToString('N')
    $busy=[Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port
    $port=34306..34379 | Where-Object { $_ -notin $busy } | Select-Object -First 1
    if (!$port -or (docker ps -aq --filter "label=com.docker.compose.project=$project") -or
        (docker volume ls -q --filter "name=$project") -or (docker network ls -q --filter "name=$project")) {throw 'Resource collision'}
    $env:TEST_PORT=$port
    $env:TEST_SECRETS="$root/artifacts/g2/$project/private"
    New-Item -ItemType Directory $env:TEST_SECRETS | Out-Null
    icacls $env:TEST_SECRETS /inheritance:r /grant:r "$([Security.Principal.WindowsIdentity]::GetCurrent().Name):(OI)(CI)F" | Out-Null
    New-LocalKey $env:TEST_SECRETS mysql_root
    $file="$root/deploy/dev/isolated.yaml"
    Set-ManagedTrialSubnet 215
    $networkFile="$root/deploy/dev/trial-network.yaml"
    $config=docker compose --env-file NUL -p $project -f $file -f $networkFile config --format json | ConvertFrom-Json
    $db=$config.services.db
    if ($config.networks.default.ipam.config[0].subnet -ne $env:HWJY_TRIAL_SUBNET -or
        $config.name -ne $project -or $db.image -ne $image -or $db.container_name -or
        @($config.services.psobject.Properties).Count -ne 1 -or $db.ports.Count -ne 1 -or
        $db.ports[0].host_ip -ne '127.0.0.1' -or $db.ports[0].published -ne "$port" -or $db.ports[0].target -ne $port -or
        $config.volumes.data.external -or $config.volumes.data.name -ne "${project}_data" -or
        $config.networks.default.external -or $config.networks.default.name -ne "${project}_default" -or
        $db.volumes.Count -ne 2 -or ($db.volumes | Where-Object type -eq volume).source -ne 'data' -or
        [IO.Path]::GetFullPath(($db.volumes | Where-Object type -eq bind).source) -ne [IO.Path]::GetFullPath("$root/deploy/dev/mysql-local.sh") -or
        [IO.Path]::GetFullPath($config.secrets.mysql_root.file) -ne [IO.Path]::GetFullPath("$env:TEST_SECRETS/mysql_root")) {throw 'Unsafe Compose expansion'}
    docker compose --env-file NUL -p $project -f $file -f $networkFile up -d --wait --wait-timeout 120 db | Out-Host
    $proof=Get-DbProof $project db $port "${project}_data"
    if ((Read-Db $proof.id 'show databases') -join ',' -ne 'information_schema,mysql,performance_schema,sys') {throw 'Not empty'}
    $proof | ConvertTo-Json | Set-Content "$env:TEST_SECRETS/../proof.json"
    $proof
}
function Assert-G2Instance($proof) {
    if ($proof.project -notmatch '^hwjy-g2-01-[a-f0-9]{32}$' -or $proof.port -notin 34306..34379) {throw 'Invalid proof'}
    $env:TEST_PORT=$proof.port
    $env:TEST_SECRETS="$root/artifacts/g2/$($proof.project)/private"
    $current=Get-DbProof $proof.project db $proof.port "$($proof.project)_data"
    if ($current.id -ne $proof.id -or $current.serverUuid -ne $proof.serverUuid) {throw 'Identity changed'}
}
function Stop-G2Instance($proof) {
    Assert-G2Instance $proof
    Assert-TrialDrained $proof.id
    Stop-VerifiedTrialDatabase $proof.id $proof.project
}
function Initialize-G2Database($proof) {
    Assert-G2Instance $proof
    $env:G2_PORT=$proof.port
    $env:G2_UUID=$proof.serverUuid
    $env:G2_MARKER=[guid]::NewGuid().ToString('N')
    $env:G2_APP=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    $env:G2_MIGRATE=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    $sql=@"
CREATE DATABASE hwjy_g2_test CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin;
CREATE TABLE hwjy_g2_test.g2_test_identity (instance_uuid CHAR(36) PRIMARY KEY, port INT, marker CHAR(32));
INSERT INTO hwjy_g2_test.g2_test_identity VALUES(@@server_uuid,@@port,'$env:G2_MARKER');
CREATE DATABASE hwjy_g2_log_test CHARACTER SET utf8mb4;
CREATE USER 'g2_app'@'%' IDENTIFIED BY '$env:G2_APP' REQUIRE SSL;
CREATE USER 'g2_migrate'@'%' IDENTIFIED BY '$env:G2_MIGRATE' REQUIRE SSL;
GRANT SELECT,INSERT,UPDATE ON ``hwjy\_g2\_test``.* TO 'g2_app'@'%';
GRANT ALL PRIVILEGES ON ``hwjy\_g2\_test``.* TO 'g2_migrate'@'%';
GRANT ALL PRIVILEGES ON ``hwjy\_g2\_log\_test``.* TO 'g2_migrate'@'%';
GRANT SELECT,INSERT ON ``hwjy\_g2\_log\_test``.* TO 'g2_app'@'%';
"@
    try {Read-Db $proof.id $sql 2>$null} catch {throw 'G2 provisioning failed'}
}
