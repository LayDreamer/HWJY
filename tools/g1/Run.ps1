#requires -Version 7.2
param(
    [ValidateSet('Check','Init','Launch','Resume','Product','Activity','Govern','Map','Unmap','Verify','Demo','Test','Gate','Api','Web','Browser','StopApi','StopWeb')]
    [string]$Action='Check',
    [string]$Schedule='demo-v1',
    [switch]$Lab,[switch]$EnableLocalMock,[switch]$OfflineReference,
    [string]$Kit=$env:HWJY_G1_KIT
)
$ErrorActionPreference='Stop'
if ((Get-Location).Path -ne [IO.Path]::GetFullPath("$PSScriptRoot/../..")) { throw 'Run from Source' }
if ($OfflineReference -and $Action -ne 'Gate') { throw 'Offline reference is only for Gate' }
if ($Action -eq 'Gate') {
    if (!$OfflineReference) { throw 'Specify -OfflineReference to avoid connecting to the retained development database' }
    $oldStack=[Environment]::GetEnvironmentVariable('HWJY_G1_LOCAL','Process')
    try {
        $env:HWJY_G1_LOCAL=$null
        & pwsh -NoProfile -File tools/run-quality-gate.ps1 -Mode Full -DockerMySql -G1OfflineReference
        if ($LASTEXITCODE) { throw 'Full Gate failed' }
    } finally {
        if ($null -eq $oldStack) { $oldStack=[NullString]::Value }
        [Environment]::SetEnvironmentVariable('HWJY_G1_LOCAL',$oldStack,'Process')
    }
    return
}
if ($Action -eq 'Check') {
    & "$PSScriptRoot/Verify-Kit.ps1" -Kit $Kit
    . "$PSScriptRoot/Local.ps1"
    $sdk = & dotnet --version
    if ($LASTEXITCODE -or $sdk -notmatch '^10\.') { throw 'Expected .NET SDK 10' }
    $node = & node -v
    if ($LASTEXITCODE -or $node -notmatch '^v\d+\.\d+\.\d+$') { throw 'Cannot verify Node.js' }
    $version = [version]$node.Substring(1)
    if (!(($version.Major -eq 20 -and $version.Minor -ge 19) -or
        ($version.Major -eq 22 -and $version.Minor -ge 13) -or $version.Major -ge 24)) { throw 'Node.js does not meet the UI engine constraint' }
    $endpoint = Invoke-Engine context inspect desktop-linux --format '{{.Endpoints.docker.Host}}'
    if ($env:DOCKER_HOST -or $endpoint -ne 'npipe:////./pipe/dockerDesktopLinuxEngine') { throw 'Expected local Docker Desktop Linux pipe' }
    $server = Invoke-Engine version --format '{{.Server.Version}}'
    foreach ($image in $images.Values | Sort-Object -Unique) {
        $identity = Invoke-Engine image inspect $image --format '{{.Id}}'
        if ($identity -notmatch '^sha256:[a-f0-9]{64}$') { throw "Missing $image" }
        Write-Host "Image $image local"
    }
    $uiRoot = 'ui/zhontai.ui.admin.vue3'
    $ui = Get-Content "$uiRoot/package.json" -Raw | ConvertFrom-Json
    $null = Get-Command pnpm -CommandType Application,ExternalScript -ErrorAction Stop
    if (!(Test-Path "$uiRoot/node_modules/vite/bin/vite.js")) { throw 'Install the UI dependencies first' }
    Write-Host "PowerShell $($PSVersionTable.PSVersion), .NET $sdk, Node $node, Docker $server, UI requires $($ui.packageManager)"
    if (Test-Path -LiteralPath $stateFile) { Write-Host "$stack identity on disk. Resume or Launch will verify the existing containers." }
    else { Write-Host "$stack has no identity on disk. Init will require fresh resources." }
    return
}
if (@($env:ASPNETCORE_ENVIRONMENT,$env:DOTNET_ENVIRONMENT) | Where-Object { $_ -and $_ -ne 'Development' }) { throw 'Development only' }
if (!$EnableLocalMock) { throw 'Explicit -EnableLocalMock required' }
if ($Schedule -cnotmatch '^[A-Za-z0-9_.-]{1,96}$') { throw 'Invalid schedule key' }
$environmentBefore=@{}
foreach ($key in 'ASPNETCORE_ENVIRONMENT','DOTNET_ENVIRONMENT','HWJY_G1_LOCAL','HWJY_G1_ROOT','ADMINCORE_CONFIGCENTER_PATH','VITE_API_URL','VITE_OPEN') {
    $environmentBefore[$key]=[Environment]::GetEnvironmentVariable($key,'Process')
}
try {
    if ($Action -eq 'Launch') {
        if (!(Test-Path 'ui/zhontai.ui.admin.vue3/node_modules/vite/bin/vite.js')) { throw 'Install the UI dependencies first' }
        & dotnet build src/ZhonTai.sln -c Release -m:1 -nodeReuse:false --tl:off
        if ($LASTEXITCODE) { throw 'Release build failed' }
        $actions=@()
        $stackName=if ($Lab) {'lab'} else {'demo'}
        if (Test-Path -LiteralPath "$PSScriptRoot/../../../Runtime/G1-02/$stackName/instances.json") { $actions+='Resume' }
        $actions+=@('Init','Demo','Api','Web')
        foreach ($step in $actions) {
            & $PSCommandPath -Action $step -Lab:$Lab -Schedule $Schedule -Kit $Kit -EnableLocalMock
        }
        return
    }
    if ($Action -eq 'Init') {
        & "$PSScriptRoot/Initialize.ps1" -EnableLocalMock -Lab:$Lab -Kit $Kit
        return
    }
    . "$PSScriptRoot/Local.ps1"
    . "$PSScriptRoot/Provision.ps1"
    Open-LocalStack -Resume:($Action -eq 'Resume')
    if ($Action -eq 'Resume') { return }
    Set-LocalEnvironment
    function Invoke-Collection([string]$Alias) {
        Invoke-G1 @('schedule',$Alias,$Schedule)
        $bin=if ($r1) {'bin/R1'} else {'bin'}
        & dotnet "src/collectors/HWJY.Collector.Nanda/$bin/Release/net10.0/HWJY.Collector.Nanda.dll"  $Alias $Schedule
        if ($LASTEXITCODE) { throw 'Nanda collector failed' }
    }
    function Test-CollectionLedgers {
        foreach ($server in 'ods','main') {
            $db=if ($server -eq 'ods') {'hwjy_g1_capture'} else {'hwjy_g1_main'}
            $queries=Get-Content -LiteralPath "database/mysql/g1-local/verify.$server.sql" -Raw -Encoding UTF8
            $checks=@(Invoke-LocalSql $server $queries g1_migrate $db)
            if ($checks.Count -ne @($queries -split "`n" | Where-Object { $_ -cmatch '^SELECT ' }).Count) { throw "Incomplete $server verification" }
            foreach ($check in $checks) {
                if ($check -cnotmatch '^([a-z.-]+)\s+1$') { throw "Failed $server check: $check" }
                Write-Host "$($Matches[1]) PASS"
            }
        }
        Invoke-G1 @('verify')
    }
    . "$PSScriptRoot/Serve.ps1"
    switch ($Action) {
        'Browser' {
            if (!$Lab) { throw 'Browser automation requires Lab' }
            Start-LocalComponent Api
            Start-LocalComponent Web
            $old=$env:HWJY_G1_BROWSER
            $modules=$env:NODE_PATH
            try {
                $env:HWJY_G1_BROWSER='isolated-lab'
                $bundled="$env:USERPROFILE/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules"
                if (!$env:NODE_PATH -and (Test-Path "$bundled/playwright-core")) { $env:NODE_PATH=$bundled }
                & node tools/g1/browser.cjs
                if ($LASTEXITCODE) { throw 'G1 browser acceptance failed' }
                Invoke-G1 @('govern')
                Test-CollectionLedgers
            } finally { $env:HWJY_G1_BROWSER=$old; $env:NODE_PATH=$modules }
        }
        'Test' { & "$PSScriptRoot/Test.ps1" }
        'Api' { Start-LocalComponent Api }
        'Web' { Start-LocalComponent Web }
        'StopApi' { Stop-LocalComponent Api }
        'StopWeb' { Stop-LocalComponent Web }
        'Product' { Invoke-Collection product }
        'Activity' { Invoke-Collection activity }
        'Govern' { Invoke-G1 @('govern') }
        'Map' { Invoke-G1 @('map') }
        'Unmap' { Invoke-G1 @('unmap') }
        'Verify' { Test-CollectionLedgers }
        'Demo' {
            Invoke-Collection product
            Invoke-G1 @('govern')
            Invoke-Collection activity
            Invoke-G1 @('govern')
            Invoke-G1 @('map')
            Test-CollectionLedgers
        }
        default { throw 'Unknown action' }
    }
} finally {
    foreach ($key in $environmentBefore.Keys) {
        $oldValue=$environmentBefore[$key]
        if ($null -eq $oldValue) { $oldValue=[NullString]::Value }
        [Environment]::SetEnvironmentVariable($key,$oldValue,'Process')
    }
}
