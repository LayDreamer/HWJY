# Dot-source only from Lab.ps1 after Compose and SQL identity checks.
$api=[int]$p.api
$web=[int]$p.web
if($api -lt 42010 -or $api -ge 44000 -or $web -lt 44100 -or $web -ge 46000){throw 'Port range'}
if($Action -eq 'Stop'){
    foreach($name in 'web','api'){
        $file="$lab/$name.pid"
        if(!(Test-Path $file)){continue}
        $info=Get-Content $file -Raw | ConvertFrom-Json
        $process=Get-Process -Id $info.pid -ErrorAction SilentlyContinue
        if($process){
            if($process.StartTime.ToUniversalTime().Ticks.ToString() -ne $info.start -or
               $process.Path -ne $info.exe -or !(Get-NetTCPConnection -OwningProcess $process.Id -State Listen -LocalAddress 127.0.0.1 -LocalPort $info.port)){throw 'Owner changed'}
            Stop-Process -InputObject $process
            if(!$process.WaitForExit(15000)){throw 'Exit timeout'}
        }
        Remove-Item -LiteralPath $file
    }
    Assert-Quiescent
    return
}
$portList=[Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port
if($api -in $portList -or ($api+1) -in $portList -or $web -in $portList -or (Test-Path "$lab/api.pid") -or (Test-Path "$lab/web.pid")){throw 'Port or PID already used'}
if($env:HWJY_FORMAL_PROFILE -or $env:HWJY_G1_LOCAL -or $env:ADMINCORE_ENABLE_P0_ACCEPTANCE_FIXTURES){throw 'Other profile active'}
$out="$root/artifacts/ct-host"
dotnet publish src/modules/admin/ZhonTai.Admin.Host -c Release --no-build --no-restore -o $out *> "$lab/publish.log"
$center="$dir/ConfigCenter"
[IO.Directory]::CreateDirectory($center) | Out-Null
Get-ChildItem "$out/ConfigCenter" -File -Filter '*.json' | Where-Object { $_.BaseName -notmatch '\.' -or $_.Name -like '*.Development.json' } | Copy-Item -Destination $center
$assemblies=@('ZhonTai.Admin','Hwjy.G0')
if($Action -eq 'Start'){$assemblies+='HWJY.Marketing'}
$attrs=@{
    AppConfig=@{assemblyNames=$assemblies;corUrls=@("http://127.0.0.1:$web");urls=@("http://127.0.0.1:$api");varifyCode=@{enable=$false};swagger=@{url="http://127.0.0.1:$api"}}
    Kestrel=@{Endpoints=@{Default=@{Url="http://127.0.0.1:$api"};Grpc=@{Url="http://127.0.0.1:$($api+1)"}}}
    JwtConfig=@{SecurityKey=Read-LabKey jwt}
}
$attrs | ConvertTo-Json -Depth 8 | Set-Content "$center/zzCt.Development.json" -Encoding utf8NoBOM
function Start-LabProcess($name,$exe,$arguments,$work,$port,$path){
    $proc=Start-Process -FilePath $exe -ArgumentList $arguments -WorkingDirectory $work -WindowStyle Hidden -PassThru -RedirectStandardOutput "$dir/$name.out" -RedirectStandardError "$dir/$name.err"
    # A just-launched process may not report its image yet. Corroborate before writing a PID.
    $expectedPath=[IO.Path]::GetFullPath((Get-Command -CommandType Application "$exe.exe" | Select-Object -First 1).Source)
    $startAt=$proc.StartTime.ToUniversalTime().Ticks.ToString()
    for($attempt=0;$attempt -lt 40 -and !$proc.Path -and !$proc.HasExited;$attempt++){
        Start-Sleep -Milliseconds 50
        $proc.Refresh()
    }
    if(!$expectedPath -or $proc.HasExited -or $proc.Path -ne $expectedPath -or
       $proc.StartTime.ToUniversalTime().Ticks.ToString() -ne $startAt){
        # This is the original Start-Process handle. Do not leave an unrecorded child.
        if(!$proc.HasExited -and $proc.StartTime.ToUniversalTime().Ticks.ToString() -eq $startAt){
            Stop-Process -InputObject $proc -ErrorAction Stop
            if(!$proc.WaitForExit(15000)){throw 'Unconfirmed child shutdown'}
        }
        throw 'Unconfirmed application image'
    }
    @{pid=$proc.Id;start=$startAt;port=$port;exe=$proc.Path} | ConvertTo-Json | Set-Content "$lab/$name.pid"
    for($i=0;$i -lt 60;$i++){
        if($proc.HasExited){throw "$name process exited"}
        try{
            $r=Invoke-WebRequest "http://127.0.0.1:$port/$path" -NoProxy -TimeoutSec 2
            if($r.StatusCode -eq 200 -and ($name -eq 'api' -or $r.Content -match "127\.0\.0\.1:$api")){
                if(!(Get-NetTCPConnection -OwningProcess $proc.Id -State Listen -LocalAddress 127.0.0.1 -LocalPort $port)){throw 'PID mismatch'}
                Write-Host "$name ready on loopback $port"
                return
            }
        }catch{}
        Start-Sleep -Milliseconds 500
    }
    throw "$name not ready"
}
$env:VITE_API_URL="http://127.0.0.1:$api"
$env:VITE_OPEN='false'
if($Action -eq 'Start'){
    Start-LabProcess web node @('node_modules/vite/bin/vite.js','--host','127.0.0.1','--port',$web,'--strictPort') "$root/ui/zhontai.ui.admin.vue3" $web 'env.config.js'
}
$env:ASPNETCORE_ENVIRONMENT='Development'
$env:DOTNET_ENVIRONMENT='Development'
$env:ADMINCORE_CONFIGCENTER_PATH=$center
$env:DbConfig__ConnectionString="Server=127.0.0.1;Port=$($p.port);Database=ct_main;User ID=ct_app;Password=$(Read-LabKey app);SslMode=Required;Allow User Variables=true"
$env:DbConfig__Dbs__0__ConnectionString="Server=127.0.0.1;Port=$($p.port);Database=ct_log;User ID=ct_log;Password=$(Read-LabKey log);SslMode=Required;Allow User Variables=true"
$env:HWJY_I01='A03'
$env:P0SchemaGuard__Enabled='true'
$env:P0SchemaGuard__ServerUuid=$p.serverUuid
$env:P0SchemaGuard__ManifestPath="$root/database/i01-a03.json"
$env:P0SchemaGuard__LogManifestPath="$root/database/mysql/dev-log.json"
$env:P0SchemaGuard__Database='ct_main'
$env:P0SchemaGuard__LogDatabase='ct_log'
$env:P0SchemaGuard__Account='ct_app@%'
$env:P0SchemaGuard__LogAccount='ct_log@%'
$env:CT_API_PORT=$api
$env:CT_INDEX_KEY=Read-LabKey index
$env:CT_LAB_UUID=$p.serverUuid
$env:HWJY_CT_LAB=if($Action -eq 'Start'){'isolated'}else{$null}
$env:Kestrel__Endpoints__Default__Url="http://127.0.0.1:$api"
$env:Kestrel__Endpoints__Grpc__Url="http://127.0.0.1:$($api+1)"
Start-LabProcess api dotnet @('ZhonTai.Admin.Host.dll') $out $api 'health/ready'
$spec=Invoke-RestMethod "http://127.0.0.1:$api/doc/admin/swagger/admin/swagger.json" -NoProxy
$routes=@($spec.paths.psobject.Properties.Name | Where-Object {$_ -match 'code-?trace'})
$routes
if($Action -eq 'Default' -and $routes.Count){throw 'Unexpected candidate endpoints'}
