$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
$root = (Resolve-Path "$PSScriptRoot/../..").Path
if ((Get-Location).Path -ne $root -or (docker context show) -ne 'desktop-linux' -or $env:DOCKER_HOST) { throw '请从 Source 使用本机 desktop-linux' }
$runtime = [IO.Path]::GetFullPath("$root/../Runtime/Docker")
$image='mysql:8.4.11@sha256:0f51e63e537a1f176423fa03ef559aabe6fa4372a53160a44bc7e75da7d15364'
function New-LocalKey($dir,$name,$size=32) {
    $file="$dir/$name"
    if (!(Test-Path -LiteralPath $file)) {
        $value=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes($size)).ToLowerInvariant()
        $stream=[IO.File]::Open($file,'CreateNew','Write','None')
        try { $stream.Write([Text.Encoding]::ASCII.GetBytes($value)) } finally { $stream.Dispose() }
    }
}
function Read-Db($id,$query) {
    $query | docker exec -i $id bash /opt/hwjy/mysql-local.sh -N -B
}
function Get-DbProof($project,$service,$port,$volume,[switch]$OfflineReference) {
    $file=if($project -eq 'hwjy'){"$runtime/compose.yaml"}else{"$PSScriptRoot/isolated.yaml"}
    $id=docker compose -p $project -f $file ps -q $service
    if (!$id -or @($id).Count -ne 1) {throw '数据库实例不唯一'}
    $ct=(docker inspect $id | ConvertFrom-Json)[0]
    $binding=$ct.NetworkSettings.Ports."${port}/tcp"
    $net=if($project -eq 'hwjy'){'hwjy_db'}else{"${project}_default"}
    $v=(docker volume inspect $volume | ConvertFrom-Json)[0]
    $n=(docker network inspect $net | ConvertFrom-Json)[0]
    if ($ct.Config.Image -ne $image -or $ct.Image -ne (docker image inspect $image --format '{{.Id}}') -or
        $ct.Config.Labels.'com.docker.compose.project' -ne $project -or $ct.Config.Labels.'com.docker.compose.service' -ne $service -or
        !$ct.State.Running -or $ct.State.Health.Status -ne 'healthy' -or $binding.Count -ne 1 -or $binding[0].HostIp -ne '127.0.0.1' -or $binding[0].HostPort -ne "$port" -or
        ($ct.Mounts | Where-Object Destination -eq '/var/lib/mysql').Name -ne $volume -or
        $v.Labels.'com.docker.compose.project' -ne $project -or $n.Labels.'com.docker.compose.project' -ne $project -or
        $ct.NetworkSettings.Networks.$net.NetworkID -ne $n.Id -or @($ct.NetworkSettings.Networks.psobject.Properties).Count -ne 1) {throw '实例归属不匹配'}
    if ($OfflineReference) {
        # Only the pre-existing reference is inspected offline. All fresh trial databases still require SQL proof.
        if ($project -cne 'hwjy' -or $service -cne 'mysql' -or $volume -cne 'hwjy_mysql_data' -or $port -ne 3306) {
            throw '离线身份核对仅限开发实例对照'
        }
        $ids = @(docker exec $id cat /var/lib/mysql/auto.cnf | Where-Object { $_ -cmatch '^server-uuid=[a-f0-9-]{36}$' })
        $argsList = (docker exec $id cat /proc/1/cmdline) -split [char]0
        $listening = docker exec $id cat /proc/net/tcp /proc/net/tcp6
        if ($ids.Count -ne 1 -or $argsList[0] -notmatch 'mysqld$' -or
            @($argsList -match '^--lower[-_]case[-_]table[-_]names').Count -ne 1 -or
            $argsList -notcontains '--lower-case-table-names=1' -or
            @($argsList -match '^--(port|datadir)' | Where-Object { $_ -notin '--port=3306','--datadir=/var/lib/mysql','--datadir=/var/lib/mysql/' }).Count -ne 0 -or
            !($listening -match ':0CEA\s+\S+\s+0A\s')) { throw '开发对照实例的进程、数据目录或端口无法确认' }
        $uuid=$ids[0].Split('=')[1]
        if ($uuid -ne ([guid]$uuid).ToString()) {throw '开发对照 UUID 异常'}
        Write-Host 'Development identity checked offline. No SQL connection to port 3306.'
    } else {
        $identity=Read-Db $id "select concat(@@server_uuid,'|',@@port,'|',@@datadir,'|',@@lower_case_table_names)"
        $uuid=$identity.Split('|')[0]
        if ($identity -ne "$uuid|$port|/var/lib/mysql/|1" -or $uuid -ne ([guid]$uuid).ToString()) { throw 'MySQL 身份异常' }
    }
    [pscustomobject]@{id=$ct.Id;serverUuid=$uuid;port=$port;dataDirectory='/var/lib/mysql/';project=$project;network=$net;volume=$volume;image=$image;started=$ct.State.StartedAt}
}
function Get-DevProof([switch]$OfflineReference) {
    $proof=Get-DbProof hwjy mysql 3306 hwjy_mysql_data -OfflineReference:$OfflineReference
    if ($proof.serverUuid -ne (Get-Content "$runtime/server.uuid" -Raw).Trim()) {throw '开发实例身份不符'}
    $proof
}
function Set-ManagedTrialSubnet([ValidateSet(214,215)][int]$Pool) {
    $used=docker network inspect @(docker network ls -q) --format '{{range .IPAM.Config}}{{println .Subnet}}{{end}}'
    $env:HWJY_TRIAL_SUBNET=1..254 | ForEach-Object {"10.$Pool.$_.0/28"} | Where-Object {$_ -notin $used} | Get-Random
    if (!$env:HWJY_TRIAL_SUBNET) { throw 'No free isolated trial subnet' }
    Write-Host "Trial subnet=$env:HWJY_TRIAL_SUBNET"
}
function Start-Trial([int]$port,[switch]$OfflineReference) {
    if ($OfflineReference -and $port -ne 33306) { throw '离线对照仅允许本机 Docker Full' }
    $dev=Get-DevProof -OfflineReference:$OfflineReference
    if ($port -notin 33306,33307 -or [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port -contains $port) {throw '验收端口冲突'}
    $project='hwjyt'+[guid]::NewGuid().ToString('N')
    $env:TEST_PORT=$port
    $env:TEST_SECRETS="$runtime/.secrets/$project"
    New-Item -ItemType Directory $env:TEST_SECRETS | Out-Null
    New-LocalKey $env:TEST_SECRETS mysql_root
    Set-ManagedTrialSubnet 214
    docker compose -p $project -f "$PSScriptRoot/isolated.yaml" -f "$PSScriptRoot/trial-network.yaml" up -d --wait --wait-timeout 120 db | Out-Host
    $proof=Get-DbProof $project db $port "${project}_data"
    if ($proof.serverUuid -eq $dev.serverUuid -or (Read-Db $proof.id 'show databases') -join ',' -ne 'information_schema,mysql,performance_schema,sys') {throw '验收实例非空或与开发冲突'}
    $proof | Add-Member -NotePropertyMembers @{
        offline=[bool]$OfflineReference
        issuedAt=[DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
        referenceId=$dev.id
        referenceStart=$dev.started
        referenceUuid=$dev.serverUuid
    }
    $proof
}
function Assert-TrialProof($proof,[switch]$OfflineReference) {
    $age=[DateTimeOffset]::UtcNow.ToUnixTimeSeconds()-[long]$proof.issuedAt
    if ($age -lt 0 -or $age -gt 3600 -or $proof.offline -isnot [bool] -or $proof.offline -ne [bool]$OfflineReference -or
        ($OfflineReference -and $proof.port -ne 33306) -or "$env:TEST_PORT" -cne "$($proof.port)" -or
        $env:TEST_SECRETS -cne "$runtime/.secrets/$($proof.project)") { throw '证明过期或上下文改变，拒绝操作' }
    if ($proof.project -notmatch '^hwjyt[a-f0-9]{32}$' -or $proof.port -notin 33306,33307) {throw '拒绝清理'}
    $current=Get-DbProof $proof.project db $proof.port "$($proof.project)_data"
    foreach ($field in 'id','serverUuid','started','port','network','volume','dataDirectory','image','project') {
        if (!$current.$field -or $current.$field -cne $proof.$field) { throw '验收库身份改变，拒绝操作' }
    }
    $dev=Get-DevProof -OfflineReference:$OfflineReference
    if ($current.serverUuid -eq $dev.serverUuid -or $dev.id -cne $proof.referenceId -or
        $dev.started -cne $proof.referenceStart -or $dev.serverUuid -cne $proof.referenceUuid) { throw '对照身份改变，拒绝操作' }
    $current
}
function Assert-TrialDrained($id) {
    for ($i=0; $i -lt 30; $i++) {
        $sessions=@(Read-Db $id "SELECT COUNT(*) FROM information_schema.processlist WHERE id<>CONNECTION_ID() AND user NOT IN ('event_scheduler','system user')")
        if ($LASTEXITCODE -ne 0 -or $sessions.Count -ne 1 -or $sessions[0] -notmatch '^[0-9]+$') { throw 'Cannot prove database drain' }
        if ($sessions[0] -eq '0') { Write-Host 'Trial SQL sessions=0'; return }
        Start-Sleep -Seconds 1
    }
    throw 'Active database sessions remain. Stop all clients before retrying.'
}
function Stop-Trial($proof,[switch]$OfflineReference) {
    $current=Assert-TrialProof $proof -OfflineReference:$OfflineReference
    Assert-TrialDrained $current.id
    Stop-VerifiedTrialDatabase $current.id $current.project
}
function Initialize-Local($proof,$dir) {
    $id=$proof.id
    $dbs=@(Read-Db $id "select schema_name from information_schema.schemata where schema_name not in ('sys','mysql','information_schema','performance_schema')")
    if (@($dbs | Where-Object {$_ -notin 'admincore_host','admincore_host_log'}).Count) {throw '非专用实例'}
    if (!$dbs.Count) {
        foreach ($key in 'app','log','migrate','jwt') { New-LocalKey $dir $key }
        New-LocalKey $dir admin 12
        $sql="CREATE DATABASE admincore_host CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci; CREATE DATABASE admincore_host_log CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;"
        foreach ($key in 'app','log','migrate') {
            $value=[IO.File]::ReadAllText("$dir/$key")
            if ($value -cnotmatch '^[0-9a-f]{64}$') {throw '本地凭据格式错误'}
            $sql+="CREATE USER 'hwjy_$key'@'%' IDENTIFIED BY '$value';"
        }
        $sql+=@"
GRANT SELECT,INSERT,UPDATE,DELETE ON ``admincore\_host``.* TO 'hwjy_app'@'%';
GRANT SELECT,INSERT ON ``admincore\_host\_log``.* TO 'hwjy_log'@'%';
GRANT SELECT,INSERT,UPDATE,DELETE,CREATE,ALTER,INDEX,DROP ON ``admincore\_host``.* TO 'hwjy_migrate'@'%';
GRANT SELECT,INSERT,UPDATE,DELETE,CREATE,ALTER,INDEX,DROP ON ``admincore\_host\_log``.* TO 'hwjy_migrate'@'%';
"@
        try {Read-Db $id $sql 2>$null} catch { throw '建库或授权失败，请核实部分执行状态' }
    } elseif ($dbs.Count -ne 2) {throw '不完整双库'}
    dotnet tools/Hwjy.Init/bin/Release/net10.0/Hwjy.Init.dll $proof.serverUuid $dir 127.0.0.1 $proof.port
}

function Stop-VerifiedTrialDatabase([string]$id,[string]$project) {
    $ids=@(docker ps -aq --no-trunc --filter "label=com.docker.compose.project=$project" --filter 'label=com.docker.compose.service=db')
    if ($LASTEXITCODE -or $ids.Count -ne 1 -or $ids[0] -cne $id) {throw 'Database service identity mismatch'}
    docker stop --time 90 $id
    if ($LASTEXITCODE) {throw 'Database stop failed'}
    $ended=@(docker inspect --format '{{.Id}} {{.State.Status}} {{.State.Running}} {{.State.ExitCode}} {{.State.OOMKilled}}' $id)
    if ($LASTEXITCODE -or $ended.Count -ne 1 -or $ended[0] -cne "$id exited false 0 false") {throw 'Abnormal trial database shutdown'}
    Write-Host "Database $project exited=0 running=false oom=false"
}
