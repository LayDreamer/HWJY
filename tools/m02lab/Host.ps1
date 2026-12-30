function Confirm-M02Api {
    if (!(Test-Path "$lab/api.pid.json")) {throw 'Missing API ownership record'}
    $meta=Get-Content "$lab/api.pid.json" -Raw | ConvertFrom-Json
    $process=Get-Process -Id $meta.pid -ErrorAction Stop
    $listeners=@(Get-NetTCPConnection -State Listen -OwningProcess $process.Id)
    if ($meta.tag -ne $state.tag -or $process.StartTime.ToUniversalTime().Ticks.ToString() -ne $meta.start -or
        $process.ProcessName -ne 'dotnet' -or $listeners.Count -ne 2 -or @($listeners | Where-Object LocalAddress -ne '127.0.0.1').Count -or
        $state.api -notin $listeners.LocalPort -or $state.grpc -notin $listeners.LocalPort) {throw 'API ownership or loopback check failed'}
    return $process
}
function Invoke-M02Host([string]$Operation, [switch]$WithoutDesign) {
    $api="http://127.0.0.1:$($state.api)"
    $grpc="http://127.0.0.1:$($state.grpc)"
    if ($Operation -eq 'StopApi') {
        $process=Confirm-M02Api
        Stop-Process -InputObject $process -ErrorAction Stop
        if (!$process.WaitForExit(15000)) {throw 'API did not exit'}
        Write-Host 'Owned API stopped'
        return
    }
    if ($Operation -eq 'TestLogin') {
        $null=Confirm-M02Api
        $body=@{userName='owner';password=(Read-M02Key owner)} | ConvertTo-Json
        $login=Invoke-RestMethod "$api/api/admin/auth/login" -Method Post -ContentType application/json -Body $body -NoProxy -SkipHttpErrorCheck
        if (!$login.data.accessToken) {throw "API login failed $($login.code)"}
        Write-Host 'Password login passed'
        $scope=Invoke-RestMethod "$api/api/admin/campaign-design/scope" -Headers @{Authorization="Bearer $($login.data.accessToken)"} -NoProxy -SkipHttpErrorCheck
        if (!$scope.success) {throw "M02 scope failed $($scope.code)"}
        Write-Host 'Scope passed'
        $spec=Invoke-RestMethod "$api/doc/admin/swagger/admin/swagger.json" -NoProxy -SkipHttpErrorCheck
        $paths=@($spec.paths.PSObject.Properties.Name | Where-Object {$_ -match 'campaign-design'})
        if ($paths.Count -ne 9) {throw "Swagger found $($paths.Count) routes"}
        Write-Host 'Swagger campaign-design routes=9'
        return
    }
    if ($Operation -ne 'Api') {throw 'Unknown operation'}
    $bound=[Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port
    if ($state.api -in $bound -or $state.grpc -in $bound) {throw 'API or gRPC port in use'}
    Confirm-M02Idle
    Invoke-M02Runner Report
    $srcHost="$src/src/modules/admin/ZhonTai.Admin.Host/bin/Release/net10.0"
    $dir="$lab/host-"+[guid]::NewGuid().ToString('N').Substring(0,8)
    $null=New-Item -Path $dir -ItemType Directory
    Get-ChildItem -LiteralPath $srcHost -Exclude 'logs','Log','uploads','Upload' | Copy-Item -Destination $dir -Recurse
    $hashes=@{}
    foreach ($assembly in 'HWJY.Marketing','HWJY.Marketing.Contracts','ZhonTai.Admin.Host','ZhonTai.Admin.Core') {
        $hashes[$assembly]=(Get-FileHash "$dir/$assembly.dll").Hash
        if ($hashes[$assembly] -ne (Get-FileHash "$srcHost/$assembly.dll").Hash) {throw 'Binary hash mismatch'}
    }
    $center="$dir/ConfigCenter"
    $settings=@{
        Kestrel=@{Endpoints=@{Default=@{Url=$api};Grpc=@{Url=$grpc;Protocols='Http2'}}}
        RpcConfig=@{Endpoints=@(@{Name='admin';HttpUrl=$api;GrpcUrl=$grpc})}
        TaskScheduler=@{Modules=@(@{Name='admin';HttpUrl=$api;GrpcUrl=$grpc});AlerEmail=@{Enable=$false}}
        AppConfig=@{
            assemblyNames=@('ZhonTai.Admin','Hwjy.G0','HWJY.Marketing')
            urls=@($api);corUrls=@("http://127.0.0.1:$($state.web)");varifyCode=@{enable=$false}
            log=@{operation=$true;method='Grpc'}
        }
        JwtConfig=@{SecurityKey=(Read-M02Key 'jwt')}
    }
    $settings | ConvertTo-Json -Depth 7 | Set-Content "$center/zzM02.Development.json" -Encoding utf8NoBOM
    $env:ADMINCORE_CONFIGCENTER_PATH=$center
    $env:HWJY_I01='A06'
    $env:P0SchemaGuard__Enabled='true'
    $env:P0SchemaGuard__ServerUuid=$state.uuid
    $env:P0SchemaGuard__Database='hwjy_m02_main'
    $env:P0SchemaGuard__LogDatabase='hwjy_m02_log'
    $env:P0SchemaGuard__Account='m02_app@%'
    $env:P0SchemaGuard__LogAccount='m02_log@%'
    $env:P0SchemaGuard__ManifestPath=(Resolve-Path "$src/database/i01-a06.json").Path
    $env:P0SchemaGuard__LogManifestPath=(Resolve-Path "$src/database/mysql/dev-log.json").Path
    $env:DbConfig__ConnectionString="Server=127.0.0.1;Port=$($state.port);Database=hwjy_m02_main;User ID=m02_app;Password=$(Read-M02Key 'm02_app');SslMode=Required"
    $env:DbConfig__Dbs__0__ConnectionString="Server=127.0.0.1;Port=$($state.port);Database=hwjy_m02_log;User ID=m02_log;Password=$(Read-M02Key 'm02_log');SslMode=Required"
    $env:NO_PROXY='127.0.0.1,localhost'
    # Keep the lab proof mandatory even in the negative test. Only the child Host omits the switch.
    if ($WithoutDesign) { $env:HWJY_M02_LAB=$null }
    $process=Start-Process -FilePath dotnet -ArgumentList @('ZhonTai.Admin.Host.dll') -WorkingDirectory $dir -WindowStyle Hidden -PassThru -RedirectStandardOutput "$dir/api.out" -RedirectStandardError "$dir/api.err"
    @{pid=$process.Id;start=$process.StartTime.ToUniversalTime().Ticks.ToString();tag=$state.tag;dir=$dir;hashes=$hashes} | ConvertTo-Json -Depth 3 | Set-Content "$lab/api.pid.json" -Encoding utf8NoBOM
    for ($i=0;$i -lt 70;$i++) {
        if ($process.HasExited) {throw 'Host exited. Inspect the private logs.'}
        try {$ready=(Invoke-WebRequest "$api/health/ready" -NoProxy -TimeoutSec 2 -SkipHttpErrorCheck).StatusCode -eq 200} catch {$ready=$false}
        if ($ready) {
            $null=Confirm-M02Api
            Write-Host "M02 Release Host ready at $api (loopback, verified binaries)"
            return
        }
        Start-Sleep -Milliseconds 600
    }
    throw 'Host readiness timed out'
}
