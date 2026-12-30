#requires -Version 7.2
# Only for the two G1-02 local stacks. Secrets never enter command arguments or the repository.
$ErrorActionPreference = 'Stop'
$stack = if ($Lab) { 'lab' } else { 'demo' }
$r1 = $env:HWJY_G1_LAB_SLOT -ceq 'r1'
$clone = $r1 -and $env:HWJY_G1_R2_CLONE -ceq 'isolated'
$parallelLab = $env:HWJY_G1_ACCEPT_SLOT -ceq 'parallel'
if ($env:HWJY_G1_ACCEPT_SLOT -and (!$parallelLab -or !$r1 -or !$Lab -or $env:HWJY_G1_R2_CLONE -or $env:HWJY_FORMAL_PROFILE)) {
    throw 'Parallel acceptance requires a separate R1 mock Lab'
}
$runtime = if ($clone) {[IO.Path]::GetFullPath("$PSScriptRoot/../../../Runtime/G103-R2-restore")} elseif ($r1) {[IO.Path]::GetFullPath("$PSScriptRoot/../../../Runtime/G103-R1")} else { [IO.Path]::GetFullPath("$PSScriptRoot/../../../Runtime/G1-02")}
$homeDir = Join-Path $runtime $stack
$stateFile = "$homeDir/instances.json"
$images = @{ source='mysql:5.7.44'; ods='mysql:8.4.11'; main='mysql:8.4.11' }
$isolated = $env:HWJY_G1_LAB_SLOT -ceq 'isolated'
if ($env:HWJY_G1_LAB_SLOT -and (!$Lab -or (!$isolated -and !$r1))) { throw 'Unknown Lab slot' }
$ports = if ($parallelLab) { @{ source=35521; ods=35522; main=35523 } } elseif ($clone) { @{ source=35511; ods=35512; main=35513 } } elseif ($r1) { @{ source=35501; ods=35502; main=35503 } } elseif ($isolated) { @{ source=35491; ods=35492; main=35493 } } elseif ($Lab) { @{ source=35481; ods=35482; main=35483 } } else { @{ source=35471; ods=35472; main=35473 } }
$OutputEncoding = [Text.UTF8Encoding]::new($false)
function Invoke-Engine {
    $result = & docker --context desktop-linux @args
    if ($LASTEXITCODE -ne 0) { throw 'Local Docker operation failed' }
    $result
}
function Read-Secret([string]$Name) {
    $value = [IO.File]::ReadAllText("$homeDir/$Name.key").Trim()
    if ($value -cnotmatch '^[A-F0-9]{48}$') { throw 'Invalid local secret' }
    $value
}
function Invoke-LocalSql([string]$Server,[string]$Sql,[string]$Account='root',[string]$Db='') {
    $entry = $state[$Server]
    if (!$entry -or !$verified[$Server]) { throw 'Unverified container' }
    $key = if ($Account -eq 'root') { "$Server-root" } else { $Account }
    $previous = $env:MYSQL_PWD
    try {
        $env:MYSQL_PWD = Read-Secret $key
        $opts = @('--context','desktop-linux','exec','-i','-e','MYSQL_PWD',$entry.id,'mysql','--protocol=tcp','-h127.0.0.1','--default-character-set=utf8mb4','-B','-N','-u',$Account)
        if ($Db) { $opts += $Db }
        $rows = $Sql | & docker @opts 2>&1
        if ($LASTEXITCODE -ne 0) {
            $message = ($rows -join ' ')
            $number = [regex]::Match($message,'ERROR \d+ \(\w+\)( at line \d+)?').Value
            throw "MySQL $Server/$Account $number (SQL and parameters suppressed)"
        }
        $rows
    } finally { $env:MYSQL_PWD = $previous }
}
function Confirm-LocalServer([string]$Server,[switch]$Creating) {
    $entry = $state[$Server]
    $expectedName = "hwjy-g102-$stack-$Server-$($state.tag)"
    if ($entry.id -cnotmatch '^[a-f0-9]{64}$' -or $entry.port -ne $ports[$Server]) { throw 'Bad identity' }
    $meta = (Invoke-Engine inspect --type container $entry.id | ConvertFrom-Json)[0]
    $binding = $meta.NetworkSettings.Ports.'3306/tcp'
    $volume = @($meta.Mounts | Where-Object Destination -eq '/var/lib/mysql')
    $net = "hwjy-g102-$stack-$($state.tag)"
    if ($meta.Id -ne $entry.id -or $meta.Name -ne "/$expectedName" -or !$meta.State.Running -or
        $meta.Config.Labels.'hwjy.g102' -ne $state.tag -or $meta.Config.Image -ne $images[$Server] -or
        $meta.NetworkSettings.Networks.$net.NetworkID -ne $state.network -or $meta.HostConfig.NetworkMode -ne $net -or
        $binding.Count -ne 1 -or $binding[0].HostIp -ne '127.0.0.1' -or $binding[0].HostPort -ne "$($ports[$Server])" -or
        $volume.Count -ne 1 -or $volume[0].Type -ne 'volume' -or !$volume[0].Name) { throw 'Local ownership/port mismatch' }
    $verified[$Server] = $true
    $proof = Invoke-LocalSql $Server "SELECT CONCAT(@@server_uuid,'|',@@datadir,'|',@@port,'|',version())"
    if ($proof -notmatch '^([a-f0-9-]{36})\|/var/lib/mysql/\|3306\|([0-9.]+)$' -or "mysql:$($Matches[2])" -ne $images[$Server]) { throw 'Server mismatch' }
    $uuid = $Matches[1]
    if ($Creating) {
        $entry.uuid = $uuid
        $entry.volume = $volume[0].Name
        $entry.image = $meta.Image
        if ((Invoke-LocalSql $Server "SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name NOT IN ('mysql','sys','information_schema','performance_schema')") -ne '0') { throw 'Not fresh' }
    }
    if ($entry.uuid -ne $uuid -or $entry.volume -ne $volume[0].Name -or $entry.image -ne $meta.Image) { throw 'Instance mismatch' }
    Write-Host "$stack $Server 127.0.0.1:$($entry.port) $proof verified"
}
function Save-LocalState { $state | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $stateFile -Encoding utf8NoBOM }
function Resume-LocalContainers {
    $net="hwjy-g102-$stack-$($state.tag)"
    $network=(Invoke-Engine network inspect $net | ConvertFrom-Json)[0]
    if ($network.Id -ne $state.network -or $network.Labels.'hwjy.g102' -ne $state.tag) { throw 'Unverified network' }
    $stopped=@()
    foreach ($server in 'source','ods','main') {
        $entry=$state[$server]
        if ($entry.id -cnotmatch '^[a-f0-9]{64}$' -or $entry.port -ne $ports[$server]) { throw 'Missing local proof' }
        $meta=(Invoke-Engine inspect --type container $entry.id | ConvertFrom-Json)[0]
        if ($meta.State.Running) { Confirm-LocalServer $server; continue }
        $binding=$meta.HostConfig.PortBindings.'3306/tcp'
        $volume=@($meta.Mounts | Where-Object Destination -eq '/var/lib/mysql')
        if ($meta.State.Status -ne 'exited' -or $meta.Name -ne "/hwjy-g102-$stack-$server-$($state.tag)" -or
            $meta.Id -ne $entry.id -or $meta.Config.Labels.'hwjy.g102' -ne $state.tag -or
            $meta.Config.Image -ne $images[$server] -or $meta.Image -ne $entry.image -or $meta.HostConfig.NetworkMode -ne $net -or
            $binding.Count -ne 1 -or $binding[0].HostIp -ne '127.0.0.1' -or $binding[0].HostPort -ne "$($entry.port)" -or
            $volume.Count -ne 1 -or $volume[0].Type -ne 'volume' -or $volume[0].Name -ne $entry.volume -or
            $entry.port -in [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port) {
            throw 'Refusing to restart an unverified or conflicting server'
        }
        $stopped+=$entry.id
    }
    foreach ($id in $stopped) { $null=Invoke-Engine start $id }
    foreach ($id in $stopped) {
        for ($i=0;$i -lt 90;$i++) {
            $null=& docker --context desktop-linux exec $id mysqladmin --silent --protocol=tcp --host=127.0.0.1 ping 2>$null
            if ($LASTEXITCODE -eq 0) { break }
            Start-Sleep -Seconds 1
        }
    }
    Write-Host "Resumed $($stopped.Count) verified existing containers. Rechecking all server UUIDs."
}
function Open-LocalStack([switch]$Create,[switch]$Resume) {
    $endpoint = Invoke-Engine context inspect desktop-linux --format '{{.Endpoints.docker.Host}}'
    if ($endpoint -ne 'npipe:////./pipe/dockerDesktopLinuxEngine' -or $env:DOCKER_HOST) { throw 'Expected local Docker Desktop Linux pipe' }
    if (Test-Path -LiteralPath $stateFile) {
        $script:state = Get-Content -LiteralPath $stateFile -Raw | ConvertFrom-Json -AsHashtable
        if ($state.tag -cnotmatch '^[a-f0-9]{12}$' -or $state.stack -ne $stack -or !$state.ready) { throw 'Incomplete stack, inspect manually' }
        if ($Resume) { Resume-LocalContainers }
        foreach ($server in 'source','ods','main') { Confirm-LocalServer $server }
        return
    }
    if (!$Create -or (Test-Path -LiteralPath $homeDir)) { throw 'No verified fresh local directory' }
    foreach ($port in $ports.Values) {
        if ($port -in [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port) { throw "Busy: $port" }
    }
    [IO.Directory]::CreateDirectory($homeDir) | Out-Null
    $acl = Get-Acl $homeDir
    $acl.SetAccessRuleProtection($true,$false)
    $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new([Security.Principal.WindowsIdentity]::GetCurrent().User,'FullControl','ContainerInherit,ObjectInherit','None','Allow'))
    Set-Acl -LiteralPath $homeDir -AclObject $acl
    foreach ($key in 'source-root','ods-root','main-root','g1_product_read','g1_activity_read','g1_product_agent','g1_activity_agent','g1_center','g1_work','g1_ods_query','g1_govern','g1_query','g1_migrate','g1_app','g1_log','admin','operator','reader','foreignorg','jwt','g1_test') {
        [IO.File]::WriteAllText("$homeDir/$key.key",[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24)))
    }
    $script:state = @{tag=[guid]::NewGuid().ToString('N').Substring(0,12);stack=$stack;ready=$false}
    $net = "hwjy-g102-$stack-$($state.tag)"
    $placement = @()
    $io = @()
    if ($parallelLab) {
        # Independent project, fresh volume per server. Docker also rejects broader network overlaps.
        $used = Invoke-Engine network inspect @(Invoke-Engine network ls -q) --format '{{range .IPAM.Config}}{{println .Subnet}}{{end}}'
        $subnet = 1..254 | ForEach-Object { "10.216.$_.0/28" } | Where-Object { $_ -notin $used } | Get-Random
        if (!$subnet) { throw 'No available mock subnet' }
        $placement = @('--subnet',$subnet)
        $io = @('--innodb-use-native-aio=OFF')
    } elseif ($clone) {
        # Additional isolated local rehearsal. Docker rejects an overlapping network.
        $placement = @('--subnet','10.216.83.0/28')
        $io = @('--innodb-use-native-aio=OFF')
    }
    $state.network = Invoke-Engine network create @placement --label "hwjy.g102=$($state.tag)" $net
    foreach ($server in 'source','ods','main') {
        $port = $ports[$server]
        $previous = $env:MYSQL_ROOT_PASSWORD
        try {
            $env:MYSQL_ROOT_PASSWORD = Read-Secret "$server-root"
            $cid = Invoke-Engine run --pull never -d --network $net --label "hwjy.g102=$($state.tag)" --name "hwjy-g102-$stack-$server-$($state.tag)" --memory 768m --cpus 1.5 -p "127.0.0.1:${port}:3306" -e MYSQL_ROOT_PASSWORD $images[$server] --character-set-server=utf8mb4 --collation-server=utf8mb4_bin @io --innodb-buffer-pool-size=96M
        } finally { $env:MYSQL_ROOT_PASSWORD = $previous }
        $state[$server] = @{id=$cid;port=$port}
        Save-LocalState
    }
    foreach ($server in 'source','ods','main') {
        for ($i=0;$i -lt 90;$i++) {
            $null = & docker --context desktop-linux exec $($state[$server].id) mysqladmin --silent --protocol=tcp --host="127.0.0.1" ping 2>$null
            if ($LASTEXITCODE -eq 0) { break }
            Start-Sleep -Seconds 1
        }
        Confirm-LocalServer $server -Creating
        Save-LocalState
    }
    $state.ready = $true
    Save-LocalState
}
$script:verified = @{}
function New-LocalAccount([string]$Name) {
    "CREATE USER '$Name'@'%' IDENTIFIED BY '$(Read-Secret $Name)' REQUIRE SSL;"
}
function Grant-ActivityRead {
    foreach ($table in 'Company','Product','PTask','Sheet','SheetDetail','CodeRelation','Sails','SailsDetail','SailsScanLog','Winner') {
        Invoke-LocalSql source "GRANT SELECT ON hw_ndb_mock_a15_v1.$table TO 'g1_activity_read'@'%';"
    }
}
function Initialize-MockSource {
    if (!$state.source.loaded) {
        if ((Invoke-LocalSql source "SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name NOT IN ('mysql','sys','information_schema','performance_schema')") -ne '0') { throw 'Refusing existing source' }
        foreach ($path in 'Product/01_local_init.sql','Activity15/01_local_mysql_init.sql') {
            Invoke-LocalSql source (Get-Content -LiteralPath "$runtime/kit/$path" -Raw -Encoding UTF8)
        }
        Invoke-LocalSql source @"
$(New-LocalAccount g1_product_read)
$(New-LocalAccount g1_activity_read)
GRANT SELECT ON hwjy_ndb_product_mock_v1.Product TO 'g1_product_read'@'%';
"@
        Grant-ActivityRead
        $state.source.loaded = $true
        Save-LocalState
    }
    $p = @(Invoke-LocalSql source (Get-Content "$runtime/kit/Product/02_local_verify.sql" -Raw) g1_product_read hwjy_ndb_product_mock_v1)
    $a = @(Invoke-LocalSql source (Get-Content "$runtime/kit/Activity15/02_local_mysql_check.sql" -Raw) g1_activity_read hw_ndb_mock_a15_v1)
    $m = @(Invoke-LocalSql source (Get-Content "$runtime/kit/Activity15/03_local_mysql_replay.sql" -Raw) g1_activity_read hw_ndb_mock_a15_v1)
    $counts = @(0..3 | ForEach-Object { @($m -match "^M$_\s").Count }) -join '/'
    if ($p.Count -ne 18 -or ($p[0] -replace '\s+',' ') -ne '293 293 293 222 290 3 11 60' -or
        ($p[1] -replace '\s+',' ') -ne '2019-08-02 11:59:37 2026-10-15 10:48:35 162 200 97 1' -or
        ($p[2] -replace '\s+',' ') -ne '183 110 183 110 293' -or ($p[3] -replace '\s+',' ') -ne '57 128 53' -or
        ($p[4] -replace '\s+',' ') -ne '3 6' -or (($p[8..10] | ForEach-Object { ($_ -split '\s+')[-1] }) -join '/') -ne '125/70/62' -or
        $a.Count -ne 15 -or @($a[0..9] -match 'PASS$').Count -ne 10 -or ($a[-1] -replace '\s+','/') -ne 'PASS/1/4/4/2/2/2' -or
        $counts -ne '1/4/2/2' -or $m[0] -notmatch '\s1\s1\s1\s1\sfinished') { throw 'Sample baseline mismatch' }
    $p[0..4]; 'Collision rows=3 pack_rate groups=10 top=125/70/62'; $a[0..9]; $a[-1]; "Replay $counts M0=1/1/1/1"
}
