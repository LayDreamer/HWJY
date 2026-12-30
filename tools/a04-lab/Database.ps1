. "$PSScriptRoot/../a01-install-v2/TrialNetwork.ps1"
function Get-A04Port {
    $port=Get-TrialPort -Low 36000 -High 37000 -Exclude $reserved.ToArray()
    $reserved.Add([int]$port)
    $port
}
function New-A04Database {
    if (Test-Path $statePath) {throw 'Lab already exists. Use Resume or Install.'}
    $null=New-Item -ItemType Directory -Force $lab,$evidence
    if ((Get-Item $lab).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {throw 'Private directory cannot be a link'}
    # Restrict all generated keys to the current OS identity and SYSTEM.
    $sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value

    foreach ($key in 'root','migrate','app','log','admin','jwt','maker','reviewer','other','reader') {
        $len=if ($key -in 'maker','reviewer','other','reader') {16} else {32}
        $bytes=[Security.Cryptography.RandomNumberGenerator]::GetBytes($len)
        $null=New-Item -ItemType File -Path "$lab/$key.key"
        $null=& icacls "$lab/$key.key" '/inheritance:r' '/grant:r' "*$($sid):F" '*S-1-5-18:F'
        if ($LASTEXITCODE) {throw 'Could not protect local keys'}
        $stream=[IO.File]::Open("$lab/$key.key",'Open','Write')
        try {$stream.Write([Text.Encoding]::ASCII.GetBytes([Convert]::ToHexString($bytes).ToLowerInvariant()))} finally {$stream.Dispose()}
    }
    $reserved=[Collections.Generic.List[int]]::new()
    $reserved.AddRange([int[]][Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port)
    $name='a04d03-'+[Guid]::NewGuid().ToString('N').Substring(0,14)
    if ($name -in (Invoke-A04Docker volume ls -q) -or $name -in (Invoke-A04Docker network ls --format '{{.Name}}')) {throw 'Resource collision'}
    $script:state=@{name=$name; image=Invoke-A04Docker image inspect mysql:8.4.11 --format '{{.Id}}'; port=Get-A04Port; apiPort=Get-A04Port; grpcPort=Get-A04Port; webPort=Get-A04Port}
    # The machine's default Docker subnet pool is exhausted. Docker rejects overlap.
    $subnet=Get-TrialSubnet 227
    $state.network=Invoke-A04Docker network create --subnet $subnet --label "hwjy.a04=$name" $name
    $null=Invoke-A04Docker volume create --label "hwjy.a04=$name" $name
    $state.id=Invoke-A04Docker run --pull never -d --name "$name-db" --network $name --label "hwjy.a04=$name" --memory 800m --cpus 2 -p "127.0.0.1:$($state.port):3306" --mount "type=volume,src=$name,dst=/var/lib/mysql" --mount "type=bind,src=$lab/root.key,dst=/run/secrets/root,readonly" -e MYSQL_ROOT_PASSWORD_FILE=/run/secrets/root mysql:8.4.11 --character-set-server=utf8mb4 --collation-server=utf8mb4_0900_bin --innodb-use-native-aio=OFF --innodb-buffer-pool-size=128M --skip-log-bin
    Save-A04State
    Wait-A04Database
    Confirm-A04Container
    if ((Invoke-A04Sql "select count(*) from information_schema.schemata where schema_name not in ('mysql','sys','information_schema','performance_schema')") -ne '0') {throw 'Not a fresh server'}
    $state.uuid=Invoke-A04Sql 'select @@server_uuid'
    Save-A04State
    Write-A04Proof "fresh dedicated mysql:8.4.11 project=$name loopback=$($state.port) api=$($state.apiPort) web=$($state.webPort) userSchemas=0"
    $create=@"
CREATE DATABASE hwjy_a04_main CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin;
CREATE DATABASE hwjy_a04_log CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin;
CREATE USER 'hwjy_a04_migrate'@'%' IDENTIFIED BY '$(Get-A04Secret migrate)' REQUIRE SSL;
CREATE USER 'hwjy_a04_app'@'%' IDENTIFIED BY '$(Get-A04Secret app)' REQUIRE SSL;
CREATE USER 'hwjy_a04_log'@'%' IDENTIFIED BY '$(Get-A04Secret log)' REQUIRE SSL;
GRANT SELECT, INSERT, UPDATE, DELETE, CREATE, ALTER, DROP, INDEX, REFERENCES, TRIGGER, CREATE TEMPORARY TABLES ON ``hwjy\_a04\_main``.* TO 'hwjy_a04_migrate'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE, CREATE, ALTER, DROP, INDEX ON ``hwjy\_a04\_log``.* TO 'hwjy_a04_migrate'@'%';
"@
    $null=Invoke-A04Sql $create
}


