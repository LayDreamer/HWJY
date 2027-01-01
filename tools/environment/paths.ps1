# All writable locations derive from the checkout, never the caller's current directory.
function Assert-PlainPath([string]$Path) {
    for ($part=[IO.Path]::GetFullPath($Path); $part; $part=Split-Path $part -Parent) {
        $item=Get-Item -LiteralPath $part -Force -ErrorAction SilentlyContinue
        if ($item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "拒绝链接路径 $part" }
        if ($part -eq [IO.Path]::GetPathRoot($part)) { break }
    }
}
function Get-Layout([string]$Source,[string]$RuntimeRoot) {
    $root=[IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Source))
    $gitRoot=git -C $root rev-parse --show-toplevel 2>$null
    if ($LASTEXITCODE -or !$gitRoot -or [IO.Path]::GetFullPath($gitRoot) -ne $root -or
        !(Test-Path -LiteralPath "$root/src/ZhonTai.sln")) { throw '请从有效的工程检出运行' }
    $homeDir=Split-Path $root -Parent
    $leaf=Split-Path $root -Leaf
    $prefix=if($leaf -eq 'Source'){''}else{"$leaf-"}
    $default=Join-Path $homeDir ($prefix+'Runtime')
    if (!$RuntimeRoot) { $RuntimeRoot=$env:HWJY_RUNTIME_ROOT }
    if (!$RuntimeRoot) { $RuntimeRoot=$default }
    if (![IO.Path]::IsPathFullyQualified($RuntimeRoot)) { throw '运行根必须是绝对路径' }
    $runtime=[IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($RuntimeRoot))
    if ($runtime -ne $default -and !($runtime.StartsWith("$default-",[StringComparison]::OrdinalIgnoreCase) -and
        (Split-Path $runtime -Parent) -eq $homeDir -and (Split-Path $runtime -Leaf) -match 'Runtime-[a-zA-Z0-9_-]+$')) {
        throw "请选用当前检出专属 $default 或其同级带后缀目录"
    }
    $layout=[ordered]@{Root=$root; Runtime=$runtime; Temp=(Join-Path $homeDir ($prefix+'Temp'))
        Evidence=(Join-Path $homeDir ($prefix+'Evidence')); Artifacts=(Join-Path $root 'artifacts')
        Ui=(Join-Path $root 'ui/zhontai.ui.admin.vue3'); State=(Join-Path $runtime 'engineering')}
    foreach($path in $layout.Values){ Assert-PlainPath $path }
    $layout
}
function Read-Profile($Layout) {
    $file=Join-Path $Layout.State 'profile.json'
    Assert-PlainPath $file
    $config=if(Test-Path -LiteralPath $file){
        Get-Content -LiteralPath $file -Raw | ConvertFrom-Json -AsHashtable
    }else{@{Api=28110;Frontend=28120;Worker=28130}}
    if($config.Count -ne 3){throw 'profile.json 仅接受三个服务端口'}
    $used=@()
    foreach($key in 'Api','Frontend','Worker'){
        $port=$config[$key]
        if($port -isnot [int] -and $port -isnot [long] -or $port -lt 20000 -or $port -gt 32000 -or
           $port -in $used -or ($port+1) -in $used){throw '端口必须为 20000 至 32000 且不与相邻保留端口重叠'}
        $used+=@($port,($port+1))
    }
    $config
}
function Invoke-Checked([string]$Exe,[string[]]$Arguments) {
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Exe 子进程退出码 $LASTEXITCODE" }
}
function Get-BusyPorts {
    [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port
}
function Show-Environment($Layout,$Ports,[switch]$Doctor) {
    $Layout.GetEnumerator() | ForEach-Object {Write-Host "$($_.Key) = $($_.Value) 存在=$(Test-Path -LiteralPath $_.Value)"}
    Invoke-Checked git @('--no-optional-locks','status','-sb','-uno','--no-ahead-behind')
    Invoke-Checked git @('rev-parse','HEAD')
    Write-Host "隔离开发 Development / $($Layout.State)"
    foreach($name in 'ADMINCORE_HOST_MYSQL','ADMINCORE_HOST_MYSQL_LOG','ADMINCORE_ACCEPTANCE_INSTANCE_STATE','ADMINCORE_CONFIGCENTER_PATH','DbConfig__ConnectionString','DbConfig__Dbs__0__ConnectionString','ADMINCORE_RELEASE_MYSQL'){
        Write-Host "$name 已配置=$([bool][Environment]::GetEnvironmentVariable($name))"
    }
    $keys=@(Get-ChildItem -LiteralPath $env:HWJYSigningRoot -Filter '*.snk' -File -ErrorAction SilentlyContinue)
    Write-Host "签名文件数=$($keys.Count)/7 前端依赖=$(Test-Path "$($Layout.Ui)/node_modules/vite/bin/vite.js") 后端还原=$(Test-Path src/modules/admin/ZhonTai.Admin.Host/obj/project.assets.json)"
    $busy=Get-BusyPorts
    foreach($service in 'Api','Frontend','Worker'){
        $port=$Ports[$service]
        $record=Get-ManagedProcess $Layout $service
        Write-Host "$service port=$port 占用=$($port -in $busy) 相邻占用=$(($port+1) -in $busy) 已验证PID=$($record.Id)"
    }
    Write-Host "33306 占用=$(33306 -in $busy) 33307 占用=$(33307 -in $busy)"
    if($env:ADMINCORE_ACCEPTANCE_INSTANCE_STATE){ Assert-Instance $Layout; Write-Host '已核对本树验收实例' }
    if(!$Doctor){return}
    Invoke-Checked git @('worktree','list')
    foreach($app in 'git','pwsh','dotnet','node','pnpm','python','docker'){
        if(!(Get-Command $app -ErrorAction SilentlyContinue)){Write-Warning "$app 未安装";continue}
        if($app -eq 'pnpm'){Push-Location $Layout.Ui}
        try {
            [string[]]$a=if($app -eq 'docker'){@('version','--format','{{.Server.Version}}')}else{@('--version')}
            $version=& $app @a 2>$null
            if($LASTEXITCODE){Write-Warning "$app 不可用"}else{Write-Host "$app $version"}
        } finally {if($app -eq 'pnpm'){Pop-Location}}
    }
    if($env:ADMINCORE_CONFIGCENTER_PATH -or $env:DbConfig__ConnectionString){Write-Warning '隔离启动拒绝已有主库或配置覆盖'}
}
