. "$PSScriptRoot/Common.ps1"

function Assert-A05Docker {
    $engine=docker --context desktop-linux context inspect desktop-linux --format '{{.Endpoints.docker.Host}}'
    if ($LASTEXITCODE -or $engine -ne 'npipe:////./pipe/dockerDesktopLinuxEngine') {throw 'Docker Desktop only'}
}
function Invoke-A05Docker {
    $lines=docker --context desktop-linux @args
    if ($LASTEXITCODE) { throw 'Docker operation failed' }
    $lines
}
function Assert-A05Ownership {
    if ($a05.id -notmatch '^[a-f0-9]{64}$' -or !$a05.tag) {throw 'Unknown container'}
    $tag=$a05.tag
    $fmt='{{.Id}}|{{.Name}}|{{.Config.Image}}|{{index .Config.Labels "hwjy.a05"}}|{{.HostConfig.NetworkMode}}|{{range .Mounts}}{{.Name}}:{{.Destination}}{{end}}'
    $actual=Invoke-A05Docker inspect $a05.id --format $fmt
    if ($actual -ne "$($a05.id)|/$tag-db|mysql:8.4.11|$tag|$tag-net|$tag-data:/var/lib/mysql") {throw 'Container owner mismatch'}
    $label='{{index .Labels "hwjy.a05"}}'
    if ((Invoke-A05Docker volume inspect "$tag-data" --format $label) -ne $tag -or
        (Invoke-A05Docker network inspect "$tag-net" --format $label) -ne $tag) {throw 'Volume or network owner mismatch'}
}
function Get-A05Port {
    $bind=Invoke-A05Docker port $a05.id 3306/tcp
    if ($bind -notmatch '^127\.0\.0\.1:(\d+)$') {throw 'Requires a single loopback binding'}
    $port=[int]$Matches[1]
    if ($port -lt 1024 -or $port -in 3306,33306,33307,19511,19512,19513) {throw 'Reserved port'}
    return $port
}
function Invoke-A05Local([string]$Sql,[string]$Db='') {
    $dbOption=if ($Db -eq 'admincore_host') {'--database=admincore_host'} else {''}
    $command='export MYSQL_PWD=$(cat /tmp/.a05-root); exec mysql --user=root --batch --skip-column-names --default-character-set=utf8mb4 --host=127.0.0.1 '+$dbOption
    $lines=$Sql | docker --context desktop-linux exec -i $a05.id sh -c $command 2>$null
    if ($LASTEXITCODE) {throw 'A05 local SQL rejected'}
    return $lines
}
function Assert-A05Db {
    Assert-A05Ownership
    if ((Get-A05Port) -ne $a05.dbPort -or !$a05.uuid -or
        (Invoke-A05Local 'SELECT @@server_uuid') -ne $a05.uuid) { throw 'SQL or loopback mismatch' }
}
function Invoke-A05Sql([string]$Sql) {
    # Input is trusted laboratory SQL only. Never accept web input here.
    if (!$a05.uuid -or !$a05.id) {throw 'Lab not initialized'}
    $identity = "$source|$($a05.id)|$($a05.uuid)|$($a05.dbPort)"
    if ($script:a05Validated -cne $identity) { Assert-A05Db; $script:a05Validated=$identity }
    Invoke-A05Local $Sql 'admincore_host'
}
function Wait-A05Database {
    Assert-A05Ownership
    for ($attempt=0;$attempt -lt 75;$attempt++) {
        try {
            $uuid=Invoke-A05Local 'SELECT @@server_uuid'
            if ($uuid -match '^[\da-f-]{36}$') {break}
        } catch {}
        Start-Sleep -Seconds 1
    }
    if (!$uuid -or ($a05.uuid -and $a05.uuid -ne $uuid)) {throw 'MySQL startup or UUID check failed'}
    $a05.uuid=$uuid
    $bound=Get-A05Port
    if($a05.dbPort -and $bound -ne $a05.dbPort){throw 'A05 database binding changed'}
    $a05.dbPort=$bound
    Save-A05State
    Assert-A05Db
    Write-A05Evidence "Docker owner and SQL UUID verified. $($a05.tag) MySQL 8.4.11 127.0.0.1:$($a05.dbPort)"
}
function New-A05Database {
    if ((Test-Path "$lab/instance.json") -or (Test-Path "$lab/credentials.dpapi")) {throw 'Lab exists. Resume, do not replace.'}
    $tag='a05m08'+[guid]::NewGuid().ToString('N').Substring(0,20)
    $a05=@{tag=$tag;source=$source}
    $secrets=@{app=New-A05Key;log=New-A05Key;migrate=New-A05Key;jwt=New-A05Key;admin=New-A05Key;accounts=@{}}
    foreach ($who in 'owner','delegate','expired','finance','region','warehouse','sales','other') {
        $secrets.accounts[$who]=New-A05Key 16
    }
    . "$PSScriptRoot/../a01-install-v2/TrialNetwork.ps1"
    $allocated=@()
    try {
        foreach ($name in 'webPort','apiPort','grpcPort') {
            $selected=Get-TrialPort -Low 46000 -High 47000
            $listener=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,$selected)
            $listener.ExclusiveAddressUse=$true
            $listener.Start()
            $allocated+=$listener
            $a05[$name]=$listener.LocalEndpoint.Port
            if ($a05[$name] -in 3306,33306,33307,19511,19512,19513) {throw 'Reserved port'}
        }
        $a05.dbPort=Get-TrialPort -Low 46000 -High 47000
        Save-A05Secret
        Save-A05State
        $label="hwjy.a05=$tag"
        if ((Invoke-A05Docker volume ls -q --filter "name=$tag") -or (Invoke-A05Docker network ls -q --filter "name=$tag") -or
            (Invoke-A05Docker ps -aq --filter "name=$tag")) {throw 'Resource collision'}
        $subnet=Get-TrialSubnet 226
        $a05.subnet=$subnet
        Invoke-A05Docker network create --subnet $subnet --label $label "$tag-net" | Out-Null
        Invoke-A05Docker volume create --label $label "$tag-data" | Out-Null
        # Root material is created inside the isolated container. Never put it in argv, logs or docker inspect.
        $boot='set -eu; umask 077; if [ ! -s /tmp/.a05-root ]; then openssl rand -hex 32 >/tmp/.a05-root; chown mysql /tmp/.a05-root; fi; exec docker-entrypoint.sh mysqld --innodb-use-native-aio=OFF --character-set-server=utf8mb4 --collation-server=utf8mb4_0900_ai_ci --require-secure-transport=ON'
        $a05.id=Invoke-A05Docker run --pull never -d --name "$tag-db" --label $label --network "$tag-net" --mount "type=volume,source=$tag-data,target=/var/lib/mysql" -p "127.0.0.1:$($a05.dbPort):3306" -e MYSQL_ROOT_PASSWORD_FILE=/tmp/.a05-root --entrypoint sh mysql:8.4.11 -c $boot
        Save-A05State
        Wait-A05Database
    } finally {foreach ($listener in $allocated) {$listener.Stop()}}
    if ((Invoke-A05Local "SELECT count(*) FROM information_schema.schemata WHERE schema_name NOT IN ('mysql','information_schema','performance_schema','sys')") -ne '0') { throw 'Nonempty instance' }
    Invoke-A05Local @"
CREATE DATABASE admincore_host CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;
CREATE DATABASE admincore_host_log CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;
CREATE USER 'a05_migrate'@'%' IDENTIFIED BY '$($secrets.migrate)' REQUIRE SSL;
CREATE USER 'a05_app'@'%' IDENTIFIED BY '$($secrets.app)' REQUIRE SSL;
CREATE USER 'a05_log'@'%' IDENTIFIED BY '$($secrets.log)' REQUIRE SSL;
GRANT SELECT,INSERT,UPDATE,DELETE,CREATE,ALTER,DROP,INDEX,REFERENCES,CREATE TEMPORARY TABLES ON ``admincore\_host``.* TO 'a05_migrate'@'%';
GRANT SELECT,INSERT,UPDATE,DELETE,CREATE,ALTER,DROP,INDEX,REFERENCES ON ``admincore\_host\_log``.* TO 'a05_migrate'@'%';
GRANT SELECT ON ``admincore\_host``.* TO 'a05_app'@'%';
GRANT SELECT ON ``admincore\_host\_log``.* TO 'a05_log'@'%';
"@
    Write-A05Evidence "Created empty main and log databases on dedicated volume and network. API $($a05.apiPort) web $($a05.webPort) gRPC $($a05.grpcPort)"
}
function Grant-A05Runtime {
    Assert-A05Quiescent
    if ((Invoke-A05Local "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='admincore_host' AND LEFT(table_name,7)='mkt_st_'") -ne '5') {throw 'No approved stocktake schema'}
    Invoke-A05Local @"
REVOKE ALL PRIVILEGES, GRANT OPTION FROM 'a05_app'@'%', 'a05_log'@'%';
GRANT SELECT ON ``admincore\_host``.* TO 'a05_app'@'%';
GRANT UPDATE(LastLoginIP,LastLoginTime,LastLoginCountry,LastLoginProvince,LastLoginCity) ON admincore_host.base_user TO 'a05_app'@'%';
GRANT INSERT, UPDATE(Revision,State,Payload) ON admincore_host.mkt_st_task TO 'a05_app'@'%';
GRANT INSERT, UPDATE(Authority) ON admincore_host.mkt_st_source TO 'a05_app'@'%';
GRANT INSERT ON admincore_host.mkt_st_history TO 'a05_app'@'%';
GRANT INSERT ON admincore_host.mkt_st_receipt TO 'a05_app'@'%';
GRANT INSERT ON admincore_host.mkt_st_item TO 'a05_app'@'%';
GRANT SELECT ON admincore_host_log.p0_schema_migration TO 'a05_log'@'%';
GRANT SELECT, INSERT ON admincore_host_log.base_login_log TO 'a05_log'@'%';
GRANT SELECT, INSERT ON admincore_host_log.base_operation_log TO 'a05_log'@'%';
"@
    if ($env:HWJY_CHANNEL_LAB -eq 'synthetic-v1') {
        Assert-A05Db
        Invoke-A05Sql @"
GRANT INSERT,UPDATE ON admincore_host.mkt_ch_party TO 'a05_app'@'%';
GRANT INSERT,UPDATE ON admincore_host.mkt_ch_item TO 'a05_app'@'%';
GRANT INSERT ON admincore_host.mkt_ch_event TO 'a05_app'@'%';
GRANT INSERT ON admincore_host.mkt_ch_fact TO 'a05_app'@'%';
GRANT INSERT,UPDATE ON admincore_host.pub_outbox TO 'a05_app'@'%';
GRANT INSERT ON admincore_host.pub_inbox TO 'a05_app'@'%';
"@
    }
    Write-A05Evidence 'Runtime restricted to login and task fields. History, receipt, item and both logs append-only.'
}
function Assert-A05Quiescent {
    Assert-A05Db
    foreach ($kind in 'api','web') {
        if (Test-Path "$lab/$kind.pid.json") {
            $meta=Get-Content "$lab/$kind.pid.json" -Raw | ConvertFrom-Json
            if (Get-Process -Id $meta.id -ErrorAction SilentlyContinue) {throw "Stop $kind first"}
        }
    }
    $sql="SELECT COUNT(*) FROM information_schema.processlist WHERE id<>connection_id() AND user NOT IN ('event_scheduler','system user')"
    for ($attempt=0;$attempt -lt 20;$attempt++) {
        if ((Invoke-A05Local $sql) -eq '0') { break }
        Start-Sleep -Seconds 1
    }
    if ($attempt -ge 20) {throw 'There are active SQL clients'}
    Write-A05Evidence 'Quiescent owned instance, other SQL clients=0'
}
function Stop-A05Database {
    Assert-A05Quiescent
    Invoke-A05Docker stop --timeout 60 $a05.id | Out-Null
    Write-A05Evidence "No other SQL clients, stopped owned MySQL $($a05.tag). Volume retained."
}
Assert-A05Docker


