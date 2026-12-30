#requires -Version 7.4
param([ValidateSet('check','init','infra','up','stop','status','logs','build','migrate','backup','restore','gate','debug')]
    [string]$Action='status',
    [ValidateSet('all','web','api','worker','migrate')][string]$Service='all',
    [string]$Backup)
. "$PSScriptRoot/common.ps1"
. "$PSScriptRoot/backup.ps1"
$env:KEYS="$runtime/.secrets"
$env:DB_HOST='mysql'
$env:DB_NETWORK='hwjy_db'
$env:DB_PORT='3306'
$db=@('compose','-p','hwjy','-f',"$runtime/compose.yaml")
$dc=@('compose','-p','hwjydev','-f',"$PSScriptRoot/apps.yaml")
function Build-Images {
    if ($Service -in 'all','api','worker') {
        dotnet publish src/modules/admin/ZhonTai.Admin.Host -c Release -o artifacts/dev/api
        docker @dc build api
    }
    if ($Service -in 'all','migrate') {
        dotnet publish tools/Hwjy.Init -c Release -o artifacts/dev/init
        docker @dc build migrate
    }
    if ($Service -in 'all','web') {
        Push-Location ui/zhontai.ui.admin.vue3
        try {
            pnpm.cmd install --frozen-lockfile
            pnpm.cmd run build
        } finally { Pop-Location }
        docker @dc build web
    }
}
if ($Action -eq 'init' -and !(Test-Path "$runtime/compose.yaml")) {
    if ((Test-Path $runtime) -or (docker volume ls -q --filter name=^hwjy_mysql_data$) -or
        (docker network ls -q --filter name=^hwjy_db$) -or (docker ps -aq --filter label=com.docker.compose.project=hwjy)) {
        throw '检测到已有环境，拒绝覆盖。'
    }
    New-Item -Type Directory "$runtime/scripts" | Out-Null
    Copy-Item "$PSScriptRoot/mysql.yaml" "$runtime/compose.yaml"
    Copy-Item "$PSScriptRoot/mysql-local.sh","$PSScriptRoot/New-MySqlSecret.ps1" "$runtime/scripts/"
    & "$runtime/scripts/New-MySqlSecret.ps1"
    docker @db up -d --wait mysql
    (Get-DbProof hwjy mysql 3306 hwjy_mysql_data).serverUuid | Set-Content "$runtime/server.uuid"
}
if ($Action -in 'infra','init','up') {
    if (!(Test-Path "$runtime/server.uuid")) {throw '缺少开发实例登记'}
    docker @db start mysql
    for($i=0;$i -lt 45;$i++) {
        if ((docker inspect hwjy-mysql-1 --format '{{.State.Health.Status}}') -eq 'healthy') {break}
        Start-Sleep 2
    }
}
$dev=Get-DevProof
$env:DB_UUID=$dev.serverUuid
switch ($Action) {
    'check' {docker version --format '{{.Server.Version}}';docker compose version;dotnet --version;node -v;docker @dc config --quiet;$dev}
    'infra' {docker @db ps}
    'init' {
        if ($Service -ne 'all') {throw '首次初始化需构建所有服务'}
        dotnet build tools/Hwjy.Init -c Release
        Initialize-Local $dev $env:KEYS
        Build-Images
        docker @dc run --rm migrate
        docker @dc up -d --wait api worker web
    }
    'up' {docker @dc up -d --wait api worker web}
    'build' {Build-Images}
    'migrate' {docker @dc run --rm migrate}
    'backup' {Save-LocalDatabase}
    'restore' {Test-LocalRestore $Backup}
    'stop' {docker @dc stop web worker api}
    'status' {docker @db ps;docker @dc ps}
    'logs' {
        $services=if ($Service -eq 'all') {@('web','worker','api')} else {@($Service)}
        docker @dc logs --tail 80 @services 2>&1 | Where-Object { $_ -notmatch 'password|pwd=|secret|token|authorization|bearer|server=|key=|connectionstring|cookie|\?.+=' }
    }
    'debug' {
        docker @dc stop web worker api
        $env:DbConfig__ConnectionString="Server=127.0.0.1;Database=admincore_host;User ID=hwjy_app;Password=$([IO.File]::ReadAllText("$env:KEYS/app"));SslMode=Required"
        $env:DbConfig__Dbs__0__ConnectionString="Server=127.0.0.1;Database=admincore_host_log;User ID=hwjy_log;Password=$([IO.File]::ReadAllText("$env:KEYS/log"));SslMode=Required"
        & "$root/tools/start-dev.ps1"
    }
    'gate' {
        Push-Location ui/zhontai.ui.admin.vue3
        try {pnpm.cmd install --frozen-lockfile} finally {Pop-Location}
        pwsh -NoProfile -File tools/run-quality-gate.ps1 -Mode Full -DockerMySql
    }
}
