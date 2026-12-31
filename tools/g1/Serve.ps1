# Sourced by Run.ps1 after checking Docker ownership.
function Start-LocalComponent([string]$Component) {
    $artifact = $instance.Artifact
    $apiPort = $instance.Api
    $env:HWJY_G1_API_PORT="$apiPort"
    $env:HWJY_G1_WEB_PORT="$($instance.Web)"
    $webPort = $apiPort-1
    $isApi = $Component -eq 'Api'
    $port = if ($isApi) {$apiPort} else {$webPort}
    $pidFile = "$homeDir/$Component.pid.json"
    $check = "http://127.0.0.1:$port/" + $(if ($isApi) {'health/ready'} else {'env.config.js'})
    $portsInUse = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port
    if ($port -in $portsInUse) {
        if (!(Test-Path $pidFile)) { throw 'Port in use, no ownership proof' }
        $meta = Get-Content $pidFile -Raw | ConvertFrom-Json
        $proc = Get-Process -Id $meta.pid
        if (($instance.Name -and $meta.tag -cne $state.tag) -or $proc.StartTime.ToUniversalTime().Ticks.ToString() -ne $meta.start -or
            !(Get-NetTCPConnection -LocalAddress 127.0.0.1 -LocalPort $port -OwningProcess $proc.Id -State Listen)) { throw 'Unverified service' }
        if ($isApi) {
            $bin = "src/modules/admin/ZhonTai.Admin.Host/bin/Release/net10.0"
            foreach ($dll in 'ZhonTai.Admin.Host','ZhonTai.Admin.Core','HWJY.Data','HWJY.Data.Contracts','HWJY.Collector.Local','HWJY.Collector.Core') {
                $built = (Get-FileHash "$bin/$dll.dll").Hash
                if ($built -ne $meta.hashes.$dll -or $built -ne (Get-FileHash "artifacts/g1-$artifact/host/$dll.dll").Hash) {
                    throw 'Running API differs from Release. Stop the owned API and start it again.'
                }
            }
        }
        if ((Invoke-WebRequest $check -TimeoutSec 10 -NoProxy).StatusCode -ne 200) { throw 'Not ready' }
        Write-Host "$Component already running, no restart"
        return
    }
    if ($isApi) {
        if (($port+1) -in $portsInUse) { throw 'gRPC port in use' }
        $dir = "$pwd/artifacts/g1-$artifact/host"
        & dotnet publish src/modules/admin/ZhonTai.Admin.Host -c Release --no-build --no-restore -o $dir *> "$homeDir/publish.log"
        if ($LASTEXITCODE) { throw 'Publish failed' }
        $center="$homeDir/ConfigCenter"
        [IO.Directory]::CreateDirectory($center) | Out-Null
        Get-ChildItem "$dir/ConfigCenter" -File -Filter '*.json' | Where-Object { $_.BaseName -notmatch '\.' -or $_.Name -like '*.Development.json' } |
            Copy-Item -Destination $center
        $overrides=@{
            AppConfig=@{assemblyNames=@('ZhonTai.Admin','Hwjy.G0','HWJY.Data');corUrls=@("http://127.0.0.1:$webPort");varifyCode=@{enable=(!$Lab -or ($env:HWJY_G103 -and $env:HWJY_G1_BROWSER -ne "isolated-lab"))}}
            JwtConfig=@{SecurityKey=Read-Secret jwt}
        }
        $overrides | ConvertTo-Json -Depth 6 | Set-Content "$center/zzLocal.Development.json" -Encoding utf8NoBOM
        $env:ADMINCORE_CONFIGCENTER_PATH=$center
        $exe='dotnet'; $arguments=@('ZhonTai.Admin.Host.dll')
    } else {
        $dir = "$pwd/ui/zhontai.ui.admin.vue3"
        $env:VITE_API_URL="http://127.0.0.1:$apiPort"
        $env:VITE_OPEN='false'
        $env:VITE_G1_LOCAL_MOCK='true'
        $exe='node'; $arguments=@('node_modules/vite/bin/vite.js','--host','127.0.0.1','--port',$port,'--strictPort')
    }
    $hashes=@{}
    if ($isApi) {
        foreach ($dll in 'ZhonTai.Admin.Host','ZhonTai.Admin.Core','HWJY.Data','HWJY.Data.Contracts','HWJY.Collector.Local','HWJY.Collector.Core') {
            $hashes[$dll]=(Get-FileHash "$dir/$dll.dll").Hash
            if ($hashes[$dll] -ne (Get-FileHash "src/modules/admin/ZhonTai.Admin.Host/bin/Release/net10.0/$dll.dll").Hash) { throw 'Published DLL mismatch' }
        }
    }
    $proc=$null
    try {
    $proc=Start-Process -FilePath $exe -ArgumentList $arguments -WorkingDirectory $dir -WindowStyle Hidden -PassThru -RedirectStandardOutput "$homeDir/$Component.out" -RedirectStandardError "$homeDir/$Component.err"
    @{tag=$state.tag;pid=$proc.Id;start=$proc.StartTime.ToUniversalTime().Ticks.ToString();port=$port;hashes=$hashes} | ConvertTo-Json | Set-Content $pidFile
    for($n=0;$n -lt 60;$n++){
        if ($proc.HasExited) { throw "$Component exited. Check local logs." }
        try {
            $reply = Invoke-WebRequest $check -TimeoutSec 3 -NoProxy
            if ($reply.StatusCode -eq 200 -and ($isApi -or $reply.Content -match "127\.0\.0\.1:$apiPort")) {
                Write-Host "$Component ready http://127.0.0.1:$port"
                return
            }
        } catch { }
        Start-Sleep -Milliseconds 700
    }
    throw "$Component not ready"
    } catch {
        if($proc -and !$proc.HasExited){Stop-Process -InputObject $proc; $null=$proc.WaitForExit(10000)}
        throw
    }
}
function Stop-LocalComponent([string]$Component) {
    $meta = Get-Content "$homeDir/$Component.pid.json" -Raw | ConvertFrom-Json
    $proc = Get-Process -Id $meta.pid -ErrorAction SilentlyContinue
    if (!$proc) { return }
    if (($instance.Name -and $meta.tag -cne $state.tag) -or $proc.StartTime.ToUniversalTime().Ticks.ToString() -ne $meta.start -or
        !(Get-NetTCPConnection -LocalAddress 127.0.0.1 -LocalPort $meta.port -OwningProcess $proc.Id -State Listen)) { throw 'Unverified service' }
    Stop-Process -InputObject $proc
    $proc.WaitForExit(10000) | Out-Null
}
