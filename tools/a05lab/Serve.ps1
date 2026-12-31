# Source with Lab.ps1 after verifying ownership, account and both migration histories.
function Publish-A05Host {
    $output="$lab/host"
    $project='src/modules/admin/ZhonTai.Admin.Host'
    dotnet publish $project -c Release --no-build --no-restore -o $output *> "$lab/publish.log"
    if ($LASTEXITCODE) {throw 'Release publish failed. Build the Host first.'}
    foreach ($dll in 'ZhonTai.Admin.Host','ZhonTai.Admin.Core','HWJY.Marketing') {
        if ((Get-FileHash "$project/bin/Release/net10.0/$dll.dll").Hash -ne (Get-FileHash "$output/$dll.dll").Hash) {throw 'Release DLL mismatch'}
    }
    # Private runtime overlay outside Source. NLog only records class, level and exception type.
    $center=[IO.Directory]::CreateDirectory("$lab/config")
    $acl=[Security.AccessControl.DirectorySecurity]::new()
    $acl.SetAccessRuleProtection($true,$false)
    $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new([Security.Principal.WindowsIdentity]::GetCurrent().User,'FullControl','ContainerInherit,ObjectInherit','None','Allow'))
    Set-Acl -LiteralPath $center.FullName -AclObject $acl
    Get-ChildItem -LiteralPath "$output/ConfigCenter" -Filter '*.json' -File |
        Where-Object { $_.BaseName -notmatch '\.' -or $_.Name -like '*.Development.json' } |
        Copy-Item -Destination $center.FullName
    # Development uses dev-main + dev-log. The single-schema production guard appends
    # base_login_log on the main connection even when RequiredTables is configured.
    # Lab.ps1 has already verified both release histories. Check the physical split too.
    $proof=Invoke-A05Sql @"
SELECT COUNT(*) FROM information_schema.tables
 WHERE table_schema='admincore_host' AND table_name IN('base_user','base_permission','base_api','base_task','mkt_st_task','mkt_st_source','mkt_st_history','mkt_st_receipt','mkt_st_item');
SELECT COUNT(*) FROM information_schema.tables
 WHERE table_schema='admincore_host_log' AND table_name IN('base_login_log','base_operation_log');
"@
    if ($proof.Count -ne 2 -or $proof[0] -ne '9' -or $proof[1] -ne '2') {throw 'Split database guard'}
    Write-A05Evidence 'Development split physical tables verified 9 main / 2 log, in addition to P0MigrationExecutor.Verify'
    $dbFlags=@{
        createDb=$false;syncData=$false;syncUpdateData=$false;syncStructure=$false
        generateData=$false;curd=$false;monitorCommand=$false;syncDataCurd=$false
    }
    $db=$dbFlags.Clone()
    $db.dbs=@($dbFlags)
    $endpoints=@(@{Name='admin';HttpUrl=$api;GrpcUrl=$grpc})
    @{
        Kestrel=@{Endpoints=@{Default=@{Url=$api};Grpc=@{Url=$grpc;Protocols='Http2'}}}
        RpcConfig=@{Endpoints=$endpoints}
        TaskScheduler=@{Modules=$endpoints;AlerEmail=@{Enable=$false}}
        AppConfig=@{
            urls=@($api);corUrls=@($web);assemblyNames=@('ZhonTai.Admin','Hwjy.G0','HWJY.Marketing')
            log=@{operation=$true;method='Grpc'}
            validate=@{login=$true;permission=$true;dataPermission=$true;apiDataPermission=$true}
            miniProfiler=$false;varifyCode=@{enable=$false};defaultPassword=(New-A05Key)
            swagger=@{url=$api;enableAutoSync=$false}
        }
        JwtConfig=@{securityKey=$secrets.jwt}
        DbConfig=$db
    } | ConvertTo-Json -Depth 9 | Set-Content -LiteralPath "$lab/config/zzStocktake.Development.json" -Encoding utf8NoBOM
    Copy-Item -LiteralPath "$PSScriptRoot/nlog.xml" -Destination "$output/nlog.config"
}
function Start-A05Service([string]$Kind) {
    $port=$a05["$($Kind)Port"]
    if ($Kind -eq 'api') {
        Publish-A05Host
        $wd="$lab/host"
        $exe='dotnet'
        $arguments=@('ZhonTai.Admin.Host.dll')
        $ready="$api/health/ready"
        $childEnv=@{
            ASPNETCORE_ENVIRONMENT='Development'; DOTNET_ENVIRONMENT='Development'
            HWJY_A05_LAB='stocktake-v1'; HWJY_A05_UUID=$a05.uuid; ADMINCORE_CONFIGCENTER_PATH="$lab/config"
            HWJY_I01='A05'; HWJY_I01_SAMPLE='split-v1'
            P0SchemaGuard__Enabled='true'; P0SchemaGuard__ServerUuid=$a05.uuid
            P0SchemaGuard__Database='admincore_host'; P0SchemaGuard__Account='a05_app@%'
            P0SchemaGuard__LogDatabase='admincore_host_log'; P0SchemaGuard__LogAccount='a05_log@%'
            P0SchemaGuard__ManifestPath=$(if($env:HWJY_CHANNEL_LAB -eq 'synthetic-v1'){"$source/database/i01-channel.json"}else{"$source/database/i01-a05.json"})
            P0SchemaGuard__LogManifestPath="$source/database/mysql/dev-log.json"
            DbConfig__ConnectionString="Server=127.0.0.1;Port=$($a05.dbPort);Database=admincore_host;User ID=a05_app;Password=$($secrets.app);SslMode=Required;MinimumPoolSize=1"
            DbConfig__Dbs__0__ConnectionString="Server=127.0.0.1;Port=$($a05.dbPort);Database=admincore_host_log;User ID=a05_log;Password=$($secrets.log);SslMode=Required;MinimumPoolSize=1"
            NO_PROXY='127.0.0.1,localhost'
        }
    } else {
        $wd="$source/ui/zhontai.ui.admin.vue3"
        $exe='node'
        $arguments=@('node_modules/vite/bin/vite.js','--host','127.0.0.1','--port',$port,'--strictPort')
        $ready="$web/env.config.js"
        $childEnv=@{VITE_API_URL=$api; VITE_OPEN='false';VITE_PORT=[string]$port}
    }
    $process=Start-Process -FilePath $exe -WorkingDirectory $wd -WindowStyle Hidden -PassThru -ArgumentList $arguments -Environment $childEnv -RedirectStandardOutput "$lab/$Kind.out" -RedirectStandardError "$lab/$Kind.err"
    try {
        $start=$process.StartTime.ToUniversalTime().Ticks.ToString()
        @{id=$process.Id;started=$start;port=$port;tag=$a05.tag} | ConvertTo-Json | Set-Content "$lab/$Kind.pid.json"
        for ($n=0;$n -lt 90;$n++) {
            if ($process.HasExited) {throw "$Kind exited"}
            try {
                $response=Invoke-WebRequest $ready -TimeoutSec 3 -NoProxy
                if ($response.StatusCode -eq 200 -and ($Kind -eq 'api' -or $response.Content.Contains($api))) { break }
            } catch {}
            Start-Sleep -Milliseconds 650
        }
        if ($n -eq 90) {throw "$Kind not ready"}
        $null=Assert-A05Process $Kind
        Write-A05Evidence "$Kind ready http://127.0.0.1:$port, owned loopback listener"
    } catch {
        if (!$process.HasExited) { Stop-Process -InputObject $process }
        throw
    }
}
function Start-A05Services {
    $busy=[Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port
    if ($a05.apiPort -in $busy -or $a05.grpcPort -in $busy -or (!$ApiOnly -and $a05.webPort -in $busy)) {throw 'Lab port in use'}
    Start-A05Service api
    if (!$ApiOnly) { Start-A05Service web }
}
function Stop-A05Services {
    foreach ($kind in 'web','api') {
        if (($ApiOnly -and $kind -eq 'web') -or !(Test-Path "$lab/$kind.pid.json")) {continue}
        $meta=Get-Content "$lab/$kind.pid.json" -Raw | ConvertFrom-Json
        if (!(Get-Process -Id $meta.id -ErrorAction SilentlyContinue)) {continue}
        $process=Assert-A05Process $kind
        Stop-Process -InputObject $process
        if (!$process.WaitForExit(15000)) { throw "$kind not stopped" }
        Write-A05Evidence "$kind stopped, process identity matched"
    }
}

