# Use the existing Windows acceptance runner's proof. Never fall back to developer credentials.
function Assert-Instance($Layout) {
    $file=$env:ADMINCORE_ACCEPTANCE_INSTANCE_STATE
    if(!$file -or !(Test-Path -LiteralPath $file -PathType Leaf)){throw '缺少本树 ci-mysql 实例，先运行 tools/development/session.ps1'}
    $dir=Split-Path $file -Parent
    Assert-PlainPath $file
    if((Split-Path $dir -Parent) -ne $Layout.Temp -or (Split-Path $dir -Leaf) -notmatch '^session-[a-f0-9]{32}$' -or
       $file -ne (Join-Path $dir 'process.json')){throw '拒绝其他任务数据库'}
    $state=Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    if($state.port -ne 33306 -or $state.dataDirectory -ne (Join-Path $dir 'data') -or
        !$state.serverUuid -or $state.serverUuid -ne $env:ADMINCORE_ACCEPTANCE_SERVER_UUID -or
        $state.dataDirectory -ne $env:ADMINCORE_ACCEPTANCE_DATA_DIRECTORY){throw '实例身份证据不匹配'}
    $listener=Get-NetTCPConnection -State Listen -LocalPort 33306 -LocalAddress 127.0.0.1
    $entry=@(@($state)+@($state.children) | Where-Object processId -eq $listener.OwningProcess)
    $server=Get-Process -Id $listener.OwningProcess
    if($entry.Count -ne 1 -or $server.Path -ne $state.executable -or
       $server.StartTime.ToUniversalTime().Ticks -ne ([datetime]$entry[0].startedAt).ToUniversalTime().Ticks){throw 'MySQL 监听者已变更'}
    foreach($pair in @(@('ADMINCORE_HOST_MYSQL','admincore_host'),@('ADMINCORE_HOST_MYSQL_LOG','admincore_log'))){
        $value=[Environment]::GetEnvironmentVariable($pair[0])
        if($value -cnotmatch ('^Server=127\.0\.0\.1;Port=33306;Database='+$pair[1]+';User ID=admincore_acceptance;Password=[^;\r\n]+;SslMode=Required;AllowPublicKeyRetrieval=true$')){
            throw '仅接受本次隔离启动器生成的主库与日志库'
        }
    }
}
function Get-ManagedProcess($Layout,$Service) {
    $path=Join-Path $Layout.State "$Service.json"
    Assert-PlainPath $path
    if(!(Test-Path -LiteralPath $path)){return}
    $r=Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
    if($r.root -ne $Layout.Root -or $r.runtime -ne $Layout.Runtime -or $r.service -ne $Service -or
       $r.marker -notmatch '^hwjy-[a-f0-9]{32}$' -or [int]$r.id -le 0){throw '服务记录不属于当前工作树'}
    $process=Get-Process -Id $r.id -ErrorAction SilentlyContinue
    if(!$process){return}
    $null=$process.Handle
    $line=(Get-CimInstance Win32_Process -Filter "ProcessId=$($r.id)").CommandLine
    $expected=if($Service -eq 'Frontend'){'node.exe'}else{'dotnet.exe'}
    if($process.StartTime.ToUniversalTime().Ticks -ne $r.ticks -or $process.Path -ne $r.exe -or
       (Split-Path $process.Path -Leaf) -ne $expected -or !$line -or !$line.Contains($r.marker) -or !$line.Contains($Layout.Root)){
        throw "拒绝操作 $Service，PID 已复用或启动身份不符"
    }
    $process
}
function Stop-Managed($Layout,$Service) {
    $process=Get-ManagedProcess $Layout $Service
    if(!$process){Write-Host "$Service 无本树活动进程";return}
    $process.Kill()
    if(!$process.WaitForExit(15000)){throw "$Service 未退出"}
    Write-Host "$Service 已停止 PID=$($process.Id)"
}
function Start-Managed($Layout,$Ports,$Service) {
    if(Get-ManagedProcess $Layout $Service){throw "$Service 已启动"}
    $port=$Ports[$Service]
    $busy=Get-BusyPorts
    if($port -in $busy -or ($Service -ne 'Frontend' -and ($port+1) -in $busy)){throw "$Service 端口占用"}
    $marker='hwjy-'+[guid]::NewGuid().ToString('N')
    $baseUrl="http://127.0.0.1:$port"
    $envMap=@{}
    if($Service -eq 'Frontend'){
        $cwd=$Layout.Ui
        $exe=(Get-Command node.exe).Source
        $vite=Join-Path $cwd 'node_modules/vite/bin/vite.js'
        if(!(Test-Path -LiteralPath $vite)){throw '缺少前端依赖'}
        $argv=@("--title=$marker",('"{0}"' -f $vite),'--host','127.0.0.1','--port',$port,'--strictPort')
        $envMap.VITE_API_URL="http://127.0.0.1:$($Ports.Api)"
        $envMap.VITE_OPEN='false'
        $probe="$baseUrl/"
    }else{
        if($env:ADMINCORE_CONFIGCENTER_PATH -or $env:DbConfig__ConnectionString -or $env:DbConfig__Dbs__0__ConnectionString){throw '请清除其他开发配置覆盖'}
        Assert-Instance $Layout
        $cwd=Join-Path $Layout.Root 'src/modules/admin/ZhonTai.Admin.Host/bin/Release/net10.0'
        $exe=(Get-Command dotnet.exe).Source
        $dll=Join-Path $cwd 'ZhonTai.Admin.Host.dll'
        if(!(Test-Path -LiteralPath $dll)){throw '请先 build -Target Api'}
        $db=(Get-Content "$cwd/ConfigCenter/dbconfig.Development.json" -Raw | ConvertFrom-Json).DbConfig
        if($db.dbs.Count -ne 1){throw '要求独立日志库'}
        foreach($cfg in $db,$db.dbs[0]){
            foreach($key in 'createDb','syncStructure','syncData','syncUpdateData','generateData'){
                if($cfg.$key -isnot [bool] -or $cfg.$key){throw '拒绝自动建库、同步或造数'}
            }
        }
        # HostApp reloads appsettings after command-line options. Use its dedicated ConfigCenter hook.
        $configDir=Join-Path $Layout.State $marker
        $null=New-Item -ItemType Directory -Path $configDir
        $files=git ls-files 'src/modules/admin/ZhonTai.Admin.Host/ConfigCenter/*.json'
        if($LASTEXITCODE -or !$files){throw '缺少受控配置模板'}
        foreach($file in $files){
            $name=Split-Path $file -Leaf
            if($name -notmatch '^[^.]+(\.Development)?\.json$'){continue}
            if((Get-FileHash -LiteralPath $file).Hash -ne (Get-FileHash -LiteralPath "$cwd/ConfigCenter/$name").Hash){throw '配置模板变化，请重新构建'}
            if($name -eq 'jwtconfig.json'){
                $jwt=Get-Content -LiteralPath $file -Raw | ConvertFrom-Json -AsHashtable
                $jwt.JwtConfig.Remove('securityKey')
                $jwt | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$configDir/$name"
            }else{Copy-Item -LiteralPath $file -Destination $configDir}
        }
        $envMap.JwtConfig__SecurityKey=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
        $local=@{Name='admin';HttpUrl=$baseUrl;GrpcUrl="http://127.0.0.1:$($port+1)"}
        @{Kestrel=@{Endpoints=@{Default=@{Url=$baseUrl};Grpc=@{Url=$local.GrpcUrl}}}
          RpcConfig=@{Endpoints=@($local)};TaskScheduler=@{Modules=@($local);AlerEmail=@{Enable=$false}}
          AppConfig=@{urls=@($baseUrl);corUrls=@("http://127.0.0.1:$($Ports.Frontend)")}} |
            ConvertTo-Json -Depth 6 | Set-Content "$configDir/zzEndpoints.Development.json"
        $envMap.ADMINCORE_CONFIGCENTER_PATH=$configDir
        $argv=@(('"{0}"' -f $dll),"--EngineeringRun=$marker")
        if($Service -eq 'Worker'){$argv+='--worker'}
        $envMap.DOTNET_ENVIRONMENT=$envMap.ASPNETCORE_ENVIRONMENT='Development'
        $envMap.DbConfig__ConnectionString=$env:ADMINCORE_HOST_MYSQL
        $envMap.DbConfig__Dbs__0__ConnectionString=$env:ADMINCORE_HOST_MYSQL_LOG
        $probe="$baseUrl/health/live"
    }
    foreach($key in [Environment]::GetEnvironmentVariables().Keys){
        if($key -match '^(HWJY|ADMINCORE|MYSQL|CT_|DB_|G2_|VITE_|DOTNET_|ASPNETCORE_|.*__)' -and !$envMap.ContainsKey($key)){$envMap[$key]=$null}
    }
    $log=Join-Path $Layout.State "$Service-$marker"
    $p=Start-Process -FilePath $exe -WorkingDirectory $cwd -ArgumentList $argv -Environment $envMap -WindowStyle Hidden -PassThru -RedirectStandardOutput "$log.out" -RedirectStandardError "$log.err"
    try {
        $record=@{root=$Layout.Root;runtime=$Layout.Runtime;service=$Service;id=$p.Id;exe=$exe;marker=$marker;ticks=$p.StartTime.ToUniversalTime().Ticks;port=$port}
        $record | ConvertTo-Json | Set-Content -LiteralPath "$($Layout.State)/$Service.json"
        for($n=0;$n -lt 60;$n++){
            if($p.HasExited){break}
            Start-Sleep -Milliseconds 500
            if($port -notin (Get-BusyPorts)){continue}
            $owner=Get-NetTCPConnection -State Listen -LocalPort $port -LocalAddress 127.0.0.1 -ErrorAction SilentlyContinue
            # The listener table can become visible before CIM returns the owning PID.
            if(!$owner){continue}
            if(@($owner).Count -ne 1 -or $owner.OwningProcess -ne $p.Id){
                throw "$Service 监听进程不匹配，预期 $($p.Id)，实际 $($owner.OwningProcess)"
            }
            try{$response=Invoke-WebRequest $probe -TimeoutSec 3 -NoProxy -MaximumRedirection 0 -SkipHttpErrorCheck}catch{continue}
            if($response.StatusCode -ge 400){throw "$Service 探针异常 $($response.StatusCode)"}
            if($response.StatusCode -eq 200){
                $null=Get-ManagedProcess $Layout $Service
                Write-Host "$Service PID=$($p.Id) live=200 $baseUrl"
                return
            }
        }
        throw "$Service 启动失败，检查 $log.err / .out"
    }catch{
        if(!$p.HasExited){$p.Kill();$null=$p.WaitForExit(10000)}
        throw
    }
}
function Invoke-Services($Layout,$Ports,$Target,$Action) {
    $services=if($Target -eq 'All'){@('Api','Worker','Frontend')}else{@($Target)}
    $null=New-Item -ItemType Directory -Force -Path $Layout.State
    $lockPath=Join-Path $Layout.State 'services.lock'
    Assert-PlainPath $lockPath
    $mutex=[IO.File]::Open($lockPath,'OpenOrCreate','ReadWrite','None')
    $started=@()
    try{
        foreach($service in $services){$null=Get-ManagedProcess $Layout $service}
        if($Action -ne 'start'){foreach($service in $services){Stop-Managed $Layout $service}}
        if($Action -ne 'stop'){
            foreach($service in $services){Start-Managed $Layout $Ports $service; $started+=$service}
        }
    }catch{
        foreach($service in $started){Stop-Managed $Layout $service}
        throw
    }finally{$mutex.Dispose()}
}
