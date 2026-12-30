#requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('Init','Install','Start','ClosedProbe','StopHost','Stop','Resume','RejectRollback','Check','Sql')][string]$Action)
$ErrorActionPreference='Stop'
$OutputEncoding=[Text.UTF8Encoding]::new($false)
$source=[IO.Path]::GetFullPath("$PSScriptRoot/../..")
$lab=[IO.Path]::GetFullPath("$source/../private")
$evidence=[IO.Path]::GetFullPath("$source/../evidence/lab")
$statePath="$lab/state.json"
if ($PWD.Path -ne $source -or !(Test-Path "$source/../baseline.json") -or (Test-Path "$source/.git")) {throw 'Use an A04 isolated export, from its Source root'}
if ($env:HWJY_G1_LOCAL -or $env:HWJY_FORMAL_PROFILE -or $env:DOCKER_HOST -or
    (@($env:ASPNETCORE_ENVIRONMENT,$env:DOTNET_ENVIRONMENT) | Where-Object {$_ -and $_ -ne 'Development'})) {throw 'Local Development only'}
function Invoke-A04Docker {
    $lines=& docker --context desktop-linux @args 2>&1
    if ($LASTEXITCODE) {throw "A04 Docker $($args[0]) failed. Inspect local engine."}
    $lines
}
if ((Invoke-A04Docker context inspect desktop-linux --format '{{.Endpoints.docker.Host}}') -ne 'npipe:////./pipe/dockerDesktopLinuxEngine') {throw 'Local pipe required'}
function Get-A04Secret([string]$key) {
    $value=[IO.File]::ReadAllText("$lab/$key.key").Trim()
    if ($value -cnotmatch '^[a-f0-9]{32,64}$') {throw 'Invalid lab key'}
    $value
}
function Save-A04State {
    $state | ConvertTo-Json -Depth 5 | Set-Content -Encoding utf8NoBOM -LiteralPath $statePath
}
function Write-A04Proof([string]$message) {
    $line="$(Get-Date -AsUTC -Format o) $Action $message"
    Add-Content -Encoding utf8NoBOM -LiteralPath "$evidence/operations.txt" -Value $line
    Write-Host $line
}
function Invoke-A04Sql([string]$query,[switch]$Migrate) {
    if (!$script:verified) {throw 'Unverified database container'}
    $account=if ($Migrate) {'hwjy_a04_migrate'} else {'root'}
    $previous=$env:MYSQL_PWD
    try {
        $env:MYSQL_PWD=if ($Migrate) {Get-A04Secret migrate} else {Get-A04Secret root}
        $options=@('--context','desktop-linux','exec','-i','-e','MYSQL_PWD',$state.id,'mysql','--protocol=tcp','--host=127.0.0.1','--ssl-mode=REQUIRED','--default-character-set=utf8mb4','--batch','--skip-column-names','--binary-mode','-u',$account)
        if ($Migrate) {$options+='hwjy_a04_main'}
        $response=$query | & docker @options 2>&1
        if ($LASTEXITCODE) {
            $code=[regex]::Match(($response -join ' '),'ERROR \d+ \(\w+\)( at line \d+)?').Value
            throw "A04 MySQL rejected request $code (details suppressed)"
        }
        $response
    } finally { $env:MYSQL_PWD=$previous }
}
function Confirm-A04Container([switch]$Resume) {
    if ($state.id -cnotmatch '^[0-9a-f]{64}$' -or $state.name -cnotmatch '^a04d03-[a-f0-9]{14}$' -or $state.port -lt 36000) {throw 'Invalid A04 ownership record'}
    $meta=(Invoke-A04Docker inspect --type container $state.id | ConvertFrom-Json)[0]
    $network=(Invoke-A04Docker network inspect $state.name | ConvertFrom-Json)[0]
    $volume=(Invoke-A04Docker volume inspect $state.name | ConvertFrom-Json)[0]
    $data=@($meta.Mounts | Where-Object Destination -eq '/var/lib/mysql')
    $binding=$meta.HostConfig.PortBindings.'3306/tcp'
    if ($meta.Id -ne $state.id -or $meta.Name -ne "/$($state.name)-db" -or $meta.Config.Labels.'hwjy.a04' -ne $state.name -or
        $meta.Config.Image -ne 'mysql:8.4.11' -or $meta.Image -ne $state.image -or $meta.HostConfig.NetworkMode -ne $state.name -or
        $network.Id -ne $state.network -or $network.Labels.'hwjy.a04' -ne $state.name -or $volume.Labels.'hwjy.a04' -ne $state.name -or
        $data.Count -ne 1 -or $data[0].Type -ne 'volume' -or $data[0].Name -ne $state.name -or
        $binding.Count -ne 1 -or $binding[0].HostIp -ne '127.0.0.1' -or $binding[0].HostPort -ne "$($state.port)") {throw 'Resource proof mismatch'}
    if (!$meta.State.Running) {
        if (!$Resume -or $meta.State.Status -ne 'exited' -or $state.port -in [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port) {throw 'Not running or conflicting port'}
        $null=Invoke-A04Docker start $state.id
        Wait-A04Database
        $meta=(Invoke-A04Docker inspect --type container $state.id | ConvertFrom-Json)[0]
    }
    $live=$meta.NetworkSettings.Ports.'3306/tcp'
    if ($live.Count -ne 1 -or $live[0].HostIp -ne '127.0.0.1' -or $live[0].HostPort -ne "$($state.port)" -or
        $meta.NetworkSettings.Networks.($state.name).NetworkID -ne $state.network) {throw 'Live binding mismatch'}
    $script:verified=$true
}
function Wait-A04Database {
    foreach ($i in 1..100) {
        $null=& docker --context desktop-linux exec $state.id mysqladmin --silent --host=127.0.0.1 --protocol=tcp ping 2>$null
        if (!$LASTEXITCODE) {return}
        Start-Sleep -Milliseconds 800
    }
    throw 'Database not ready'
}
$script:verified=$false
if ($Action -eq 'Init') {
    . "$PSScriptRoot/Database.ps1"
    New-A04Database
}
else {
    $script:state=Get-Content -LiteralPath $statePath -Raw -Encoding utf8 | ConvertFrom-Json -AsHashtable
    Confirm-A04Container -Resume:($Action -eq 'Resume')
}
if (!$state.uuid -or (Invoke-A04Sql "select concat(@@server_uuid,'|',version(),'|',@@port,'|',@@datadir)") -ne "$($state.uuid)|8.4.11|3306|/var/lib/mysql/") {throw 'SQL server UUID or version mismatch'}
if ($Action -eq 'Sql') {
    $sql=[Console]::In.ReadToEnd()
    if (!$sql.Trim()) {throw 'Provide SQL via stdin'}
    Invoke-A04Sql $sql -Migrate
    return
}
Write-A04Proof 'container / image / volume / network / loopback / SQL UUID verified'
if ($Action -in 'Init','Install','RejectRollback') {
    $output=& dotnet build tools/a04-lab/A04.Lab.csproj -c Release -p:NuGetAudit=false --artifacts-path tools/a04-lab/obj/build --source "$env:USERPROFILE/.nuget/packages" --nologo 2>&1
    $output | Set-Content -LiteralPath "$lab/compile.log"
    if ($LASTEXITCODE) {throw 'Lab tooling compilation failed'}
    $result=& dotnet tools/a04-lab/obj/build/bin/A04.Lab/release/A04.Lab.dll $Action $state.uuid $state.port 2>&1
    $result | ForEach-Object {Write-A04Proof "$_"}
    if ($LASTEXITCODE) {throw 'Migration or fixture verification failed'}
}
if ($Action -eq 'Install') {
    # Confine runtime grants to the two newly generated accounts on this installation.
    $null=Invoke-A04Sql @"
REVOKE ALL PRIVILEGES, GRANT OPTION FROM 'hwjy_a04_app'@'%', 'hwjy_a04_log'@'%';
GRANT SELECT ON ``hwjy\_a04\_main``.* TO 'hwjy_a04_app'@'%';
GRANT UPDATE(LastLoginIP,LastLoginTime,LastLoginCountry,LastLoginProvince,LastLoginCity) ON hwjy_a04_main.base_user TO 'hwjy_a04_app'@'%';
GRANT INSERT ON hwjy_a04_main.std_ur_command TO 'hwjy_a04_app'@'%';
GRANT INSERT ON hwjy_a04_main.std_ur_event TO 'hwjy_a04_app'@'%';
GRANT INSERT, UPDATE(current_result,revision,state,reason) ON hwjy_a04_main.std_ur_line TO 'hwjy_a04_app'@'%';
GRANT UPDATE(enabled) ON hwjy_a04_main.std_ur_scope TO 'hwjy_a04_app'@'%';
GRANT SELECT ON hwjy_a04_log.p0_schema_migration TO 'hwjy_a04_log'@'%';
GRANT SELECT, INSERT ON hwjy_a04_log.base_login_log TO 'hwjy_a04_log'@'%';
GRANT SELECT, INSERT ON hwjy_a04_log.base_operation_log TO 'hwjy_a04_log'@'%';
"@
    Write-A04Proof 'runtime grants: audit and receipt append-only, line updates restricted, log read/append only'
}
if ($Action -in 'Install','Check') {. "$PSScriptRoot/RuntimeChecks.ps1"}
if ($Action -in 'Start','ClosedProbe','StopHost','Stop') {
    . "$PSScriptRoot/Host.ps1"
    if ($Action -eq 'ClosedProbe') {
        Start-A04Host -Closed
        try {
            $url="http://127.0.0.1:$($state.apiPort)"
            $doc=Invoke-RestMethod -NoProxy "$url/doc/admin/swagger/admin/swagger.json" -TimeoutSec 20
            $names=$doc.paths.psobject.Properties.Name
            if ($names.Count -lt 10 -or ($names | Where-Object {$_ -like '/api/admin/unit-review/*'})) {throw 'Unexpected route exposure'}
            $res=Invoke-WebRequest -NoProxy -SkipHttpErrorCheck -Method Post "$url/api/admin/unit-review/scope" -ContentType application/json -Body '{}' -TimeoutSec 15
            if ($res.StatusCode -ne 404) {throw "Disabled route returned $($res.StatusCode)"}
            Write-A04Proof 'A04 unset, real Swagger routes=0, POST scope HTTP 404'
        } finally {Stop-A04Host}
    } elseif ($Action -eq 'Start') {Start-A04Host} else {Stop-A04Host}
}
if ($Action -eq 'Stop') {
    $query="SELECT COUNT(*) FROM information_schema.processlist WHERE id<>connection_id() AND (user IN ('root','hwjy_a04_migrate','hwjy_a04_app','hwjy_a04_log') OR db IN ('hwjy_a04_main','hwjy_a04_log'))"
    foreach ($i in 1..20) {
        $clients=Invoke-A04Sql $query
        if ($clients -eq '0') {break}
        Start-Sleep -Seconds 1
    }
    if ($clients -ne '0') {throw 'Connections remain. Database kept running.'}
    Write-A04Proof 'application stopped, other DB clients=0'
    $null=Invoke-A04Docker stop -t 45 $state.id
    if ((Invoke-A04Docker inspect --format '{{.State.Status}}' $state.id) -ne 'exited') {throw 'Database did not exit'}
    Write-A04Proof 'database stopped, dedicated volume retained'
}

