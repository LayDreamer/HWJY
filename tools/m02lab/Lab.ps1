#requires -Version 7.2
# Run from the standalone Source directory. State and credentials never go inside the source tree.
param(
    [ValidateSet('Create','Init','Migrate','Guard','Report','Api','StopApi','Pause','Resume','Check','TestLogin','Probe','Reconcile')]
    [string]$Action='Check',
    [switch]$EnableLocal
)
$ErrorActionPreference='Stop'
$OutputEncoding=[Text.UTF8Encoding]::new($false)
$src=[IO.Path]::GetFullPath("$PSScriptRoot/../..")
$lab=[IO.Path]::GetFullPath("$src/../Lab")
$statePath="$lab/state.json"
$image='mysql:8.4.11'
if (!$EnableLocal -or (Get-Location).Path -ne $src -or (Test-Path "$src/.git")) {throw 'Use -EnableLocal in a standalone Source export only'}
if ($env:DOCKER_HOST -or $env:HWJY_FORMAL_PROFILE -or $env:HWJY_G1_LOCAL -or
    (@($env:ASPNETCORE_ENVIRONMENT,$env:DOTNET_ENVIRONMENT) | Where-Object {$_ -and $_ -ne 'Development'})) {throw 'Local Development only'}

function Invoke-M02Docker {
    $data=& docker --context desktop-linux @args
    if ($LASTEXITCODE) {throw 'Local Docker operation failed'}
    $data
}
function Save-M02State {
    $state | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$statePath.tmp" -Encoding utf8NoBOM
    [IO.File]::Move("$statePath.tmp",$statePath,$true)
}
function Read-M02Key([string]$Name) {
    $key=[IO.File]::ReadAllText("$lab/$Name.key")
    if ($key -cnotmatch '^[0-9A-F]{48,64}$') {throw 'Invalid local secret file'}
    $key
}
function Invoke-M02Sql([string]$Sql) {
    if (!$script:verified) {throw 'Unverified container'}
    $previous=$env:MYSQL_PWD
    try {
        $env:MYSQL_PWD=Read-M02Key 'root'
        $rows=$Sql | & docker --context desktop-linux exec -i -e MYSQL_PWD $state.id mysql --protocol=tcp --host=127.0.0.1 -uroot -BN --default-character-set=utf8mb4 2>&1
        if ($LASTEXITCODE) {
            $code=[regex]::Match(($rows -join ' '),'ERROR \d+ \(\w+\)( at line \d+)?').Value
            throw "M02 SQL failed $code"
        }
        $rows
    } finally {$env:MYSQL_PWD=$previous}
}
function Get-M02Port {
    Get-TrialPort -Low 47000 -High 49000 -Exclude @($state.port,$state.api,$state.grpc,$state.web)
}
function Confirm-M02Container([switch]$Creating,[switch]$Resume) {
    if ($state.tag -cnotmatch '^m02-[0-9a-f]{12}$' -or $state.id -cnotmatch '^[0-9a-f]{64}$' -or $state.path -ne $lab) {throw 'Local identity mismatch'}
    $name=$state.tag
    $network=(Invoke-M02Docker network inspect $name | ConvertFrom-Json)[0]
    $volume=(Invoke-M02Docker volume inspect "$name-data" | ConvertFrom-Json)[0]
    $meta=(Invoke-M02Docker inspect --type container $state.id | ConvertFrom-Json)[0]
    $bind=@($meta.HostConfig.PortBindings.'3306/tcp')
    if ($network.Id -ne $state.network -or $network.Labels.'hwjy.m02' -ne $name -or $volume.Name -ne $state.volume -or
        $volume.Labels.'hwjy.m02' -ne $name -or $meta.Id -ne $state.id -or $meta.Name -ne "/$name" -or
        $meta.Config.Image -ne $image -or $meta.Image -ne $state.image -or $meta.Config.Labels.'hwjy.m02' -ne $name -or
        $meta.HostConfig.NetworkMode -ne $name -or $meta.Mounts.Count -ne 1 -or $meta.Mounts[0].Name -ne $state.volume -or
        $meta.Mounts[0].Destination -ne '/var/lib/mysql' -or $meta.Mounts[0].Type -ne 'volume' -or
        $bind.Count -ne 1 -or $bind[0].HostIp -ne '127.0.0.1' -or [int]$bind[0].HostPort -ne $state.port -or
        $state.port -in @(3306,33306,33307,19511,19512,19513)) {throw 'Unverified image, network, port or volume'}
    if (!$meta.State.Running) {
        if (!$Resume -or $meta.State.Status -ne 'exited' -or
            $state.port -in [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port) {throw 'Stopped or port conflict'}
        $null=Invoke-M02Docker start $state.id
        $meta=(Invoke-M02Docker inspect --type container $state.id | ConvertFrom-Json)[0]
    }
    $live=$meta.NetworkSettings.Ports.'3306/tcp'
    if (!$meta.State.Running -or $meta.NetworkSettings.Networks.$name.NetworkID -ne $state.network -or
        $live.Count -ne 1 -or $live[0].HostIp -ne '127.0.0.1' -or $live[0].HostPort -ne "$($state.port)") {throw 'Live endpoint mismatch'}
    for ($i=0;$i -lt 90;$i++) {
        $null=& docker --context desktop-linux exec $state.id mysqladmin --silent --protocol=tcp --host=127.0.0.1 ping 2>$null
        if (!$LASTEXITCODE) {break}
        Start-Sleep -Seconds 1
    }
    if ($LASTEXITCODE) {throw 'MySQL startup timeout'}
    $script:verified=$true
    $proof=Invoke-M02Sql "SELECT CONCAT(@@server_uuid,'|',@@port,'|',@@datadir,'|',version())"
    if ($proof -cnotmatch '^([0-9a-f-]{36})\|3306\|/var/lib/mysql/\|8\.4\.11$') {throw 'MySQL identity mismatch'}
    $uuid=$Matches[1]
    if ($Creating) {
        if ((Invoke-M02Sql "SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name NOT IN ('mysql','sys','information_schema','performance_schema')") -ne '0') {throw 'Database must be fresh'}
        $state.uuid=$uuid
        Save-M02State
    }
    if ($state.uuid -ne $uuid -or (Invoke-M02Sql "SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name NOT IN ('mysql','sys','information_schema','performance_schema','hwjy_m02_main','hwjy_m02_log')") -ne '0') {throw 'Unexpected instance or schema'}
    Write-Host "M02 isolated MySQL 8.4.11 $name loopback=$($state.port) UUID/volume/network verified api=$($state.api) grpc=$($state.grpc) web=$($state.web)"
}
function New-M02Instance {
    $pending=Test-Path "$lab/pending"
    if ((Test-Path $lab) -and (!$pending -or [IO.File]::ReadAllText("$lab/pending") -ne $src)) {throw 'Lab already exists. Never reuse an unknown instance.'}
    $img=Invoke-M02Docker image inspect $image --format '{{.Id}}'
    if ($img -cnotmatch '^sha256:[0-9a-f]{64}$') {throw 'Local pinned image unavailable'}
    $name='m02-'+[guid]::NewGuid().ToString('N').Substring(0,12)
    if ($name -in @(Invoke-M02Docker network ls --format '{{.Name}}') -or "$name-data" -in @(Invoke-M02Docker volume ls --format '{{.Name}}') -or
        $name -in @(Invoke-M02Docker ps -a --format '{{.Names}}')) {throw 'Name already used'}
    if (!$pending) {
    $null=New-Item -Path $lab -ItemType Directory
    $acl=Get-Acl $lab
    $acl.SetAccessRuleProtection($true,$false)
    $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new([Security.Principal.WindowsIdentity]::GetCurrent().User,'FullControl','ContainerInherit,ObjectInherit','None','Allow'))
    Set-Acl -LiteralPath $lab -AclObject $acl
    foreach ($user in 'root','admin','owner','reviewer','viewer','foreignorg','m02_app','m02_log','m02_migrate','jwt') {
        $length=if ($user -eq 'jwt') {32} else {24}
        [IO.File]::WriteAllText("$lab/$user.key",[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes($length)))
    }
    [IO.File]::WriteAllText("$lab/pending",$src)
    }
    . "$PSScriptRoot/../a01-install-v2/TrialNetwork.ps1"
    $script:state=@{tag=$name;path=$lab;image=$img;subnet=Get-TrialSubnet 228}
    foreach ($field in 'port','api','grpc','web') {$state[$field]=Get-M02Port}
    $state.network=Invoke-M02Docker network create --subnet $state.subnet --label "hwjy.m02=$name" $name
    Save-M02State
    $state.volume=Invoke-M02Docker volume create --label "hwjy.m02=$name" "$name-data"
    $old=$env:MYSQL_ROOT_PASSWORD
    try {
        $env:MYSQL_ROOT_PASSWORD=Read-M02Key 'root'
        $state.id=Invoke-M02Docker run -d --pull never --name $name --network $name --label "hwjy.m02=$name" --mount "type=volume,src=$name-data,dst=/var/lib/mysql" -p "127.0.0.1:$($state.port):3306" -e MYSQL_ROOT_PASSWORD $image --skip-log-bin --innodb-use-native-aio=OFF --require-secure-transport=ON
    } finally {$env:MYSQL_ROOT_PASSWORD=$old}
    Save-M02State
    Confirm-M02Container -Creating
    Invoke-M02Sql @"
CREATE DATABASE hwjy_m02_main CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin;
CREATE DATABASE hwjy_m02_log CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin;
CREATE USER 'm02_migrate'@'%' IDENTIFIED BY '$(Read-M02Key m02_migrate)' REQUIRE SSL;
CREATE USER 'm02_log'@'%' IDENTIFIED BY '$(Read-M02Key m02_log)' REQUIRE SSL;
CREATE USER 'm02_app'@'%' IDENTIFIED BY '$(Read-M02Key m02_app)' REQUIRE SSL;
GRANT SELECT,INSERT,UPDATE,DELETE,CREATE,ALTER,DROP,INDEX,REFERENCES ON ``hwjy\_m02\_main``.* TO 'm02_migrate'@'%';
GRANT SELECT,INSERT,UPDATE,DELETE,CREATE,ALTER,DROP,INDEX ON ``hwjy\_m02\_log``.* TO 'm02_migrate'@'%';
GRANT SELECT,INSERT ON ``hwjy\_m02\_log``.* TO 'm02_log'@'%';
"@
    $state.created=$true
    Save-M02State
}

if ((Invoke-M02Docker context inspect desktop-linux --format '{{.Endpoints.docker.Host}}') -ne 'npipe:////./pipe/dockerDesktopLinuxEngine') {throw 'Local Docker Desktop only'}
if (!(Test-Path $statePath) -and $Action -in 'Create','Init') {
    New-M02Instance
} else {
    $state=Get-Content $statePath -Raw | ConvertFrom-Json -AsHashtable
    Confirm-M02Container -Resume:($Action -eq 'Resume')
}
if (!$state.created) {throw 'Incomplete private lab'}
if ($Action -in 'Create','Check','Resume') {return}
. "$PSScriptRoot/App.ps1"
Invoke-M02Action $Action
