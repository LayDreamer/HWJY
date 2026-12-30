# Loaded only after local Docker identity and MySQL UUID checks in Lab.ps1.
function Assert-A04HostProcess([Diagnostics.Process]$process,$record) {
    if ($process.ProcessName -ne 'dotnet' -or $record.start -ne $process.StartTime.ToUniversalTime().Ticks.ToString() -or
        $record.apiPort -ne $state.apiPort -or $record.grpcPort -ne $state.grpcPort -or $record.name -ne $state.name) { throw 'Unverified Host identity' }
    $ports=@(Get-NetTCPConnection -State Listen -OwningProcess $process.Id -ErrorAction SilentlyContinue)
    if ($ports.Count -ne 2 -or $state.apiPort -notin $ports.LocalPort -or $state.grpcPort -notin $ports.LocalPort -or
        ($ports | Where-Object LocalAddress -ne '127.0.0.1')) {throw 'Unverified Host listener'}
}
function Stop-A04Host {
    if (!(Test-Path "$lab/api.json")) {return}
    $record=Get-Content -LiteralPath "$lab/api.json" -Raw | ConvertFrom-Json
    $process=Get-Process -Id $record.pid -ErrorAction SilentlyContinue
    if (!$process) {return}
    Assert-A04HostProcess $process $record
    Stop-Process -InputObject $process
    if (!$process.WaitForExit(15000)) {throw 'Host did not exit'}
    Write-A04Proof 'owned API stopped, no worker launched'
}
function Start-A04Host([switch]$Closed) {
    if ($PSVersionTable.PSVersion -lt [version]'7.4') {throw 'pwsh 7.4+ required'}
    $ports=@([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port)
    if ($state.apiPort -in $ports -or $state.grpcPort -in $ports -or [int]$state.apiPort -lt 36000 -or
        [int]$state.grpcPort -lt 36000 -or [int]$state.webPort -lt 36000) {throw 'Host port unavailable'}
    if ((Invoke-A04Sql "SELECT COUNT(*) FROM hwjy_a04_main.p0_schema_migration WHERE Version='20261229.403' AND Status='Succeeded'") -ne '1') {throw 'Install .403 first'}
    $dir="$lab/host"
    $project='src/modules/admin/ZhonTai.Admin.Host'
    $bin="$project/bin/Release/net10.0"
    & dotnet publish $project -c Release --no-build --no-restore -o $dir *> "$lab/publish.log"
    if ($LASTEXITCODE) {throw 'Local runtime staging failed'}
    $hashes=@{}
    foreach ($dll in 'ZhonTai.Admin.Host','ZhonTai.Admin.Core','HWJY.Data','HWJY.Data.Contracts') {
        $hashes[$dll]=(Get-FileHash "$dir/$dll.dll").Hash
        if ($hashes[$dll] -ne (Get-FileHash "$bin/$dll.dll").Hash) {throw 'Runtime differs from Release'}
    }
    $api="http://127.0.0.1:$($state.apiPort)"
    $grpc="http://127.0.0.1:$($state.grpcPort)"
    $web="http://127.0.0.1:$($state.webPort)"
    $local=@{name='admin';httpUrl=$api;grpcUrl=$grpc}
    $file="$dir/ConfigCenter/zzA04.Development.json"
    if (!(Test-Path -LiteralPath $file)) {$null=New-Item -ItemType File -Path $file}
    $sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $null=& icacls $file '/inheritance:r' '/grant:r' "*$($sid):F" '*S-1-5-18:F'
    if ($LASTEXITCODE) {throw 'Private lab config not protected'}
    # Match the G1 isolated-lab captcha setting. Native password verification, JWT and all four authorization switches stay on.
    @{
        Kestrel=@{Endpoints=@{Default=@{Url=$api};Grpc=@{Url=$grpc;Protocols='Http2'}}}
        RpcConfig=@{Endpoints=@($local)}
        TaskScheduler=@{Modules=@($local);AlerEmail=@{Enable=$false}}
        AppConfig=@{
            urls=@($api);assemblyNames=@('ZhonTai.Admin','Hwjy.G0','HWJY.Data');corUrls=@($web)
            swagger=@{url=$api};varifyCode=@{enable=$false};defaultPassword=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
            validate=@{login=$true;permission=$true;dataPermission=$true;apiDataPermission=$true}
        }
        JwtConfig=@{securityKey=Get-A04Secret jwt}
    } | ConvertTo-Json -Depth 8 | Set-Content -Encoding utf8NoBOM -LiteralPath $file
    $environment=@{
        ASPNETCORE_ENVIRONMENT='Development'; DOTNET_ENVIRONMENT='Development'
        HWJY_I01='A04'; P0SchemaGuard__Enabled='true'; P0SchemaGuard__ServerUuid=$state.uuid
        P0SchemaGuard__ManifestPath="$source/database/i01-a04.json"
        P0SchemaGuard__LogManifestPath="$source/database/mysql/dev-log.json"
        P0SchemaGuard__Database='hwjy_a04_main'; P0SchemaGuard__LogDatabase='hwjy_a04_log'
        P0SchemaGuard__Account='hwjy_a04_app@%'; P0SchemaGuard__LogAccount='hwjy_a04_log@%'
        ADMINCORE_CONFIGCENTER_PATH="$dir/ConfigCenter"; HWJY_A04_LOCAL='lab'; HWJY_A04_UUID=$state.uuid
        DbConfig__ConnectionString="Server=127.0.0.1;Port=$($state.port);Database=hwjy_a04_main;User ID=hwjy_a04_app;Password=$(Get-A04Secret app);SslMode=Required;MinimumPoolSize=1;Allow User Variables=true"
        DbConfig__Dbs__0__ConnectionString="Server=127.0.0.1;Port=$($state.port);Database=hwjy_a04_log;User ID=hwjy_a04_log;Password=$(Get-A04Secret log);SslMode=Required;MinimumPoolSize=1;Allow User Variables=true"
    }
    if ($Closed) {
        $environment.HWJY_A04_LOCAL=$null
        $environment.HWJY_A04_UUID=$null
    }
    $process=Start-Process -FilePath dotnet -ArgumentList 'ZhonTai.Admin.Host.dll' -WorkingDirectory $dir -Environment $environment -WindowStyle Hidden -PassThru -RedirectStandardOutput "$lab/api.out" -RedirectStandardError "$lab/api.err"
    $record=@{pid=$process.Id;start=$process.StartTime.ToUniversalTime().Ticks.ToString();apiPort=$state.apiPort;grpcPort=$state.grpcPort;name=$state.name;hashes=$hashes}
    $record | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$lab/api.json"
    foreach ($i in 1..75) {
        if ($process.HasExited) {throw 'Host exited, inspect restricted logs'}
        try {$status=(Invoke-WebRequest "$api/health/ready" -NoProxy -TimeoutSec 3).StatusCode} catch {$status=0}
        if ($status -eq 200) {
            Assert-A04HostProcess $process $record
            Write-A04Proof "Release binaries checked, API and gRPC loopback only, /health/ready HTTP 200, HWJY.Data SHA256=$($hashes['HWJY.Data'])"
            return
        }
        Start-Sleep -Milliseconds 500
    }
    throw 'Host readiness timed out'
}
