#requires -Version 7.5
param([Parameter(Mandatory,Position=0)]
 [ValidateSet('Setup','Start','Stop','Restart','Health','Status','Backup','Restore','Rebuild','Version','Upgrade','Rollback','WriteSample','VerifySample','Uninstall')][string]$Action,
 [string]$BackupDirectory,[switch]$ConfirmUninstall)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
$base=$PSScriptRoot
$t="$base/Lab"
$trial="$base/Trial"
$kit="$trial/tools/split"
$roles='platform','west','east','feed'
$img='mysql:8.4.11'
$release=(Get-FileHash "$base/SHA256SUMS.txt").Hash
function Invoke-SplitStep($step){pwsh -NoProfile -File "$base/Split.ps1" $step}
function Save-PrivateFile($path,$value){
    $bytes=[Text.Encoding]::UTF8.GetBytes(($value|ConvertTo-Json -Depth 12 -Compress))
    [IO.File]::WriteAllBytes($path,[Security.Cryptography.ProtectedData]::Protect($bytes,$null,'CurrentUser'))
}
function Read-PrivateFile($path){
    $bytes=[Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($path),$null,'CurrentUser')
    [Text.Encoding]::UTF8.GetString($bytes)|ConvertFrom-Json -AsHashtable
}
function Set-PrivateDirectory($path){
    icacls $path /inheritance:r /grant:r "$([Security.Principal.WindowsIdentity]::GetCurrent().Name):(OI)(CI)F" |Out-Null
}
function Get-Role($role){
    if($role -eq 'platform'){
        return @{role=$role;name="$($a05.tag)-db";port=$a05.dbPort;id=$a05.id;uuid=$a05.uuid
            volume="$($a05.tag)-data";network="$($a05.tag)-net";label='hwjy.a05';owner=$a05.tag}
    }
    $name="$($a05.tag)-$role"
    $x=Get-Content "$t/$name.json" -Raw|ConvertFrom-Json -AsHashtable
    if($x.name -cne $name){throw 'Foreign record'}
    @{role=$role;name=$name;port=$x.port;id=$x.id;uuid=$x.uuid;volume="$name-data";network=$name;label='hwjy.integration';owner=$name;net=$x.net}
}
function Assert-Resource($r){
    if($r.id -cnotmatch '^[a-f0-9]{64}$' -or $r.port -notin 46000..46999){throw 'Invalid record'}
    $c=(docker inspect --type container $r.id|ConvertFrom-Json)[0]
    $n=(docker network inspect $r.network|ConvertFrom-Json)[0]
    $v=(docker volume inspect $r.volume|ConvertFrom-Json)[0]
    $bind=$c.HostConfig.PortBindings.'3306/tcp'
    $label=$r.label
    if($r.id -cne $c.Id -or $c.Name -cne "/$($r.name)" -or $c.Config.Labels.$label -cne $r.owner -or
       $c.Image -cne $imageId -or $c.HostConfig.NetworkMode -cne $n.Name -or $n.Labels.$label -cne $r.owner -or
       ($r.net -and $r.net -cne $n.Id) -or $v.Labels.$label -cne $r.owner -or $v.Driver -ne 'local' -or
       $c.Mounts.Count -ne 1 -or $c.Mounts[0].Name -cne $r.volume -or $c.Mounts[0].Destination -cne '/var/lib/mysql' -or
       $bind.Count -ne 1 -or $bind[0].HostIp -ne '127.0.0.1' -or $bind[0].HostPort -ne "$($r.port)" -or
       @(docker ps -aq --no-trunc --filter "volume=$($r.volume)") -join ',' -cne $c.Id){throw "Foreign resource $($r.role)"}
    $c
}
function Invoke-RoleSql($r,$sql){
    $sql|docker exec -i $r.id sh -c 'export MYSQL_PWD=$(cat /tmp/.a05-root); exec mysql -uroot -h127.0.0.1 -BN --default-character-set=utf8mb4' 2>$null
}
function Wait-Role($r){
    $uuid=$null
    for($i=0;$i -lt 90;$i++){
        try{$uuid=Invoke-RoleSql $r 'SELECT @@server_uuid';if($uuid){break}}catch{}
        Start-Sleep -Milliseconds 800
    }
    if($uuid -notmatch '^[a-f0-9-]{36}$' -or ($r.uuid -and $uuid -cne $r.uuid)){throw "SQL identity mismatch $($r.role)"}
    $r.uuid=$uuid
}
function Start-Databases {
    foreach($r in $rows){
        $c=Assert-Resource $r
        if(!$c.State.Running){
            if($c.State.Status -ne 'exited' -or $c.State.ExitCode -or $c.State.OOMKilled){throw 'Unclean shutdown'}
            docker start $c.Id|Out-Null
        }
        Wait-Role $r
    }
}
function Stop-Databases {
    & ./tools/a05lab/Lab.ps1 Stop
    foreach($r in $rows){
        $c=Assert-Resource $r
        if(!$c.State.Running){continue}
        Wait-Role $r
        for($i=0;$i -lt 20;$i++){
            if((Invoke-RoleSql $r "SELECT COUNT(*) FROM information_schema.processlist WHERE ID<>CONNECTION_ID() AND USER NOT IN ('event_scheduler','system user')") -eq '0'){break}
            Start-Sleep 1
        }
        if($i -eq 20){throw 'Active database clients'}
    }
    foreach($r in $rows){
        $c=Assert-Resource $r
        if($c.State.Running){docker stop --timeout 90 $r.id|Out-Null}
        if((docker inspect $r.id --format '{{.State.Status}} {{.State.ExitCode}} {{.State.OOMKilled}}') -ne 'exited 0 false'){throw 'Unclean exit'}
    }
}
function Get-Fingerprint($r){
    $tables=Invoke-RoleSql $r "SELECT CONCAT(table_schema,'.',table_name) FROM information_schema.tables WHERE table_schema NOT IN ('mysql','sys','performance_schema','information_schema') AND table_type='BASE TABLE' AND (table_name LIKE '%migration%' OR table_name IN ('mkt_link_scope','mkt_link_grant','mkt_link_feed','mkt02_binding','mkt02_member','mkt02_audit','base_role_permission','base_user_role','pub_inbox','pub_outbox','p03_probe') OR table_schema='collect02_main') ORDER BY 1"
    if(!$tables){throw 'Missing data'}
    $query=foreach($table in $tables){
        if($table -notmatch '^\w+\.\w+$'){throw 'Unexpected table'}
        "SELECT '$table',COUNT(*) FROM $table; CHECKSUM TABLE $table EXTENDED;"
    }
    $proof=@(Invoke-RoleSql $r ($query -join ' '))
    if($proof.Count -ne 2*@($tables).Count -or ($proof -match '\sNULL$')){throw 'Incomplete fingerprint'}
    $proof
}
function Save-Role($r){
    if($r.role -eq 'platform'){
        $a05.id=$r.id;$a05.uuid=$r.uuid;$a05.dbPort=$r.port
        Save-A05State
        docker inspect $r.id --format '{{.Id}} {{.Name}} {{json .HostConfig.PortBindings}} {{json .Mounts}}' > "$t/identity.txt"
        docker network inspect $r.network --format '{{.Id}}' >> "$t/identity.txt"
    }else{$r|ConvertTo-Json|Set-Content "$t/$($r.name).json"}
}
function New-RoleContainer($r){
    $collation=if($r.role -eq 'platform'){'utf8mb4_0900_ai_ci'}else{'utf8mb4_0900_bin'}
    $boot='set -eu; umask 077; cp /var/lib/mysql/.p03 /tmp/.a05-root; chown mysql /tmp/.a05-root; exec docker-entrypoint.sh mysqld --innodb-use-native-aio=OFF --character-set-server=utf8mb4 --require-secure-transport=ON --collation-server='+$collation
    $r.id=docker create --pull never --name $r.name --label "$($r.label)=$($r.owner)" --network $r.network --mount "type=volume,source=$($r.volume),target=/var/lib/mysql" -p "127.0.0.1:$($r.port):3306" -e MYSQL_ROOT_PASSWORD_FILE=/tmp/.a05-root --entrypoint sh $img -c $boot
    Save-Role $r
    $null=Assert-Resource $r
    docker start $r.id|Out-Null
    Wait-Role $r
    Save-Role $r
}
# Binary Docker archive stream. Compress before protecting for this Windows user.
function Copy-ColdData($id,$path,[switch]$Import){
    $start=[Diagnostics.ProcessStartInfo]::new('docker')
    $start.UseShellExecute=$false
    $start.CreateNoWindow=$true
    $opts=if($Import){'cp','-a','-',("$id"+":/var/lib/mysql/")}else{'cp','-a',("$id"+":/var/lib/mysql/."),'-'}
    foreach($arg in $opts){$start.ArgumentList.Add($arg)}
    $start.RedirectStandardOutput=!$Import
    $start.RedirectStandardInput=[bool]$Import
    $buffer=[IO.MemoryStream]::new()
    if($Import){
        $bytes=[Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($path),$null,'CurrentUser')
        $buffer.Write($bytes);$buffer.Position=0
    }
    $p=[Diagnostics.Process]::Start($start)
    try{
        if($Import){
            $gzip=[IO.Compression.GZipStream]::new($buffer,[IO.Compression.CompressionMode]::Decompress)
            try{$gzip.CopyTo($p.StandardInput.BaseStream)}finally{$gzip.Dispose();$p.StandardInput.Close()}
        }else{
            $gzip=[IO.Compression.GZipStream]::new($buffer,[IO.Compression.CompressionLevel]::Fastest,$true)
            try{$p.StandardOutput.BaseStream.CopyTo($gzip)}finally{$gzip.Dispose()}
        }
        if(!$p.WaitForExit(120000) -or $p.ExitCode){throw 'Cold transfer failed'}
        if(!$Import){
            if($buffer.Length -lt 1024){throw 'Empty transfer'}
            [IO.File]::WriteAllBytes($path,[Security.Cryptography.ProtectedData]::Protect($buffer.ToArray(),$null,'CurrentUser'))
        }
    }finally{$buffer.Dispose();$p.Dispose()}
}
function Restore-Role($role){
    $primary=$role -eq 'platform'
    $owner=if($primary){$a05.tag}else{"$($a05.tag)-$role"}
    $r=@{role=$role;owner=$owner;volume="$owner-data";port=Get-TrialPort -Low 46000 -High 47000
         name=$(if($primary){"$owner-db"}else{$owner});network=$(if($primary){"$owner-net"}else{$owner})
         label=$(if($primary){'hwjy.a05'}else{'hwjy.integration'})}
    if((docker volume ls -q) -contains $r.volume -or (docker network ls --format '{{.Name}}') -contains $r.network){throw 'Resource collision'}
    $label="$($r.label)=$owner"
    if($r.port -in @($a05.webPort,$a05.apiPort,$a05.grpcPort)){throw 'Port collision'}
    $r.net=docker network create --subnet (Get-TrialSubnet 228) --label $label $r.network
    docker volume create --label $label $r.volume|Out-Null
    $r|ConvertTo-Json -Compress >> "$t/lifecycle.txt"
    $helper=docker run --pull never -d --network none --label $label --mount "type=volume,source=$($r.volume),target=/var/lib/mysql" --entrypoint sh $img -c 'trap "exit 0" TERM; while true; do sleep 1; done'
    try{
        if($helper -cnotmatch '^[0-9a-f]{64}$' -or (docker inspect $helper --format '{{.Id}} {{range .Mounts}}{{.Name}}{{end}}') -cne "$helper $($r.volume)"){throw 'Helper ownership'}
        "$helper $label $($r.volume)" >> "$t/lifecycle.txt"
        Copy-ColdData $helper "$BackupDirectory/$role.dpapi" -Import
        docker exec $helper sh -c 'set -eu; cd /var/lib/mysql; test -s .p03; test -d mysql; mv auto.cnf auto.cnf.original'
    }finally{
        docker stop --timeout 20 $helper|Out-Null
        if((docker inspect $helper --format '{{.Id}} {{.State.ExitCode}} {{.State.OOMKilled}}') -ne "$helper 0 false"){throw 'Helper stop'}
        docker container rm $helper|Out-Null
    }
    New-RoleContainer $r
    if($r.uuid -eq $backup.uuids[$role] -or ((Get-Fingerprint $r) -join '|') -cne ($backup.proof[$role] -join '|')){throw "Reconciliation failed $role"}
    "PASS $role new UUID, matched $($backup.proof[$role].Count/2) tables"
}
Invoke-SplitStep Version
if($Action -eq 'Version'){Get-Content "$base/version.json";return}
if(!$IsWindows -or $env:DOCKER_HOST -or $env:DOCKER_CONTEXT -or $env:HWJY_FORMAL_PROFILE -or $env:HWJY_G1_LOCAL -or $env:HWJY_PUB01 -or
   (docker context show) -ne 'desktop-linux' -or (docker context inspect desktop-linux --format '{{.Endpoints.docker.Host}}') -ne 'npipe:////./pipe/dockerDesktopLinuxEngine'){throw 'Local clean session only'}
$imageId=docker image inspect $img --format '{{.Id}}'
if($Action -in 'Setup','Start','Restore','Restart','Rebuild'){
    $runtimes=@(dotnet --list-runtimes)
    if(!($runtimes -match '^Microsoft.AspNetCore.App 10\.0\.\d+ ') -or !($runtimes -match '^Microsoft.NETCore.App 10\.0\.\d+ ') -or
       (node --version) -notmatch '^v24\.' -or $imageId -cnotmatch '^sha256:[0-9a-f]{64}$'){throw 'Expected .NET/ASP.NET Core 10, Node 24 and local MySQL 8.4.11'}
    if($env:ADMINCORE_ENABLE_P0_ACCEPTANCE_FIXTURES -or $env:ADMINCORE_CONFIGCENTER_PATH -or $env:DbConfig__ConnectionString -or
       $env:HWJY_LINK_DB -or $env:HWJY_LINK2_DB -or $env:HWJY_I02_DB){throw 'Conflicting injected configuration'}
}
if($Action -in 'Restore','Backup'){
    if(!$BackupDirectory -or ![IO.Path]::IsPathFullyQualified($BackupDirectory) -or $BackupDirectory -notmatch '^[A-Za-z]:\\' -or
       [IO.Path]::GetFullPath($BackupDirectory).StartsWith($base,[StringComparison]::OrdinalIgnoreCase)){throw 'Specify an independent absolute local backup path'}
    for($item=$BackupDirectory;$item;$item=[IO.Path]::GetDirectoryName($item)){
        if((Test-Path $item) -and (Get-Item -Force $item).LinkType){throw 'Linked backup'}
    }
}
$guard=[IO.File]::Open("$base/SHA256SUMS.txt",'Open','Read','Read')
$mutex=[Threading.Mutex]::new($false,"Local\P03-$release")
$held=$false
Push-Location $trial
try{
    try{$held=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$held=$true}
    if(!$held){throw 'Installation operation busy'}
    if($Action -in 'Setup','Restore'){
        if((Test-Path $t) -or (Test-Path .pub01)){throw 'Fresh extraction required'}
        Set-PrivateDirectory $base
    }
    if($Action -eq 'Setup'){
        pwsh -NoProfile -File "$base/Split.ps1" Setup -Persistent
        . ./tools/a05lab/Database.ps1
        Assert-A05Db
        Invoke-A05Local "CREATE TABLE p03_probe(id BIGINT PRIMARY KEY, note VARCHAR(80) NOT NULL); INSERT INTO p03_probe VALUES (9007199254740993,'平台恢复验证');" admincore_host
        Save-PrivateFile "$t/install.dpapi" @{release=$release;tag=$a05.tag;image=$imageId}
        return
    }
    if($Action -eq 'Restore'){
        $backup=Read-PrivateFile "$BackupDirectory/index.dpapi"
        if($backup.image -cne $imageId -or $backup.release -cne $release){throw 'Backup version mismatch'}
        foreach($role in $roles){
            $file=Get-Item -LiteralPath "$BackupDirectory/$role.dpapi"
            if($file.LinkType -or (Get-FileHash $file.FullName).Hash -cne $backup.hash[$role]){throw 'Incomplete backup'}
        }
        . ./tools/a05lab/Database.ps1
        . ./tools/a01-install-v2/TrialNetwork.ps1
        'PLATFORM-03' > "$t/persistent"
        @(docker ps -aq --no-trunc;docker volume ls -q;docker network ls -q --no-trunc) > "$t/docker-before.txt"
        $a05=@{tag='a05m08'+[guid]::NewGuid().ToString('N').Substring(0,20);source=$source}
        foreach($port in 'webPort','apiPort','grpcPort'){
            do{$value=Get-TrialPort -Low 46000 -High 47000}while($value -in $a05.Values)
            $a05[$port]=$value
        }
        $secrets=$backup.secrets
        $secrets.jwt=New-A05Key
        Save-A05Secret
        foreach($role in $roles){Restore-Role $role}
        Save-PrivateFile "$t/install.dpapi" @{release=$release;tag=$a05.tag;image=$imageId}
        Invoke-SplitStep Start
        return
    }
    if(!(Test-Path "$t/persistent")){throw 'Persistent installation required'}
    . ./tools/a05lab/Database.ps1
    $identity=Read-PrivateFile "$t/install.dpapi"
    if($identity.tag -cne $a05.tag -or $identity.image -cne $imageId -or $identity.release -cne $release){throw 'Installation mismatch'}
    $rows=foreach($role in $roles){Get-Role $role}
    foreach($r in $rows){
        $ct=Assert-Resource $r
        if($Action -eq 'Status'){"$($r.role) $($ct.Id) $($r.volume) $($ct.State.Status) 127.0.0.1:$($r.port)"}
    }
    switch($Action){
        Status {return}
        Stop {Stop-Databases;return}
        Start {Start-Databases;Invoke-SplitStep Start;return}
        Restart {Stop-Databases;Start-Databases;Invoke-SplitStep Start;return}
        Health {Invoke-SplitStep Health;return}
        Backup {
            if(Test-Path $BackupDirectory){throw 'Existing backup'}
            New-Item -ItemType Directory $BackupDirectory|Out-Null
            Set-PrivateDirectory $BackupDirectory
            & ./tools/a05lab/Lab.ps1 Stop
            Start-Databases
            $backup=@{release=$release;image=$imageId;secrets=$secrets;hash=@{};proof=@{};uuids=@{}}
            foreach($r in $rows){
                $backup.proof[$r.role]=@(Get-Fingerprint $r)
                $backup.uuids[$r.role]=$r.uuid
                $backup.proof[$r.role]
            }
            Stop-Databases
            foreach($r in $rows){
                $file="$BackupDirectory/$($r.role).dpapi"
                Copy-ColdData $r.id $file
                $backup.hash[$r.role]=(Get-FileHash $file).Hash
            }
            Save-PrivateFile "$BackupDirectory/index.dpapi" $backup
            'Cold backup complete, all databases stopped'
            return
        }
        {$_ -in 'Rebuild','Uninstall'} {
            if($Action -eq 'Uninstall' -and !$ConfirmUninstall){throw 'Explicit confirmation required. Volumes retained.'}
            Stop-Databases
            foreach($r in $rows){
                $ct=Assert-Resource $r
                if($ct.State.Running -or $ct.State.ExitCode){throw 'Unclean exit'}
                docker container rm $r.id|Out-Null
                if($Action -eq 'Rebuild'){New-RoleContainer $r}
                else{
                    if((docker network inspect $r.network --format '{{len .Containers}}') -ne '0'){throw 'Network users'}
                    docker network rm $r.network|Out-Null
                    "Retained $($r.volume)"
                }
            }
            if($Action -eq 'Rebuild'){Invoke-SplitStep Start}
            return
        }
    }
    Assert-A05Db
    $column="SELECT COUNT(*) FROM information_schema.columns WHERE table_schema='admincore_host' AND table_name='p03_probe' AND column_name='extra'"
    switch($Action){
        Upgrade {
            if((Invoke-A05Local $column) -ne '0'){throw 'Already upgraded'}
            Invoke-A05Local 'ALTER TABLE p03_probe ADD extra VARCHAR(64) NULL' admincore_host
        }
        Rollback {
            if((Invoke-A05Local $column) -ne '1' -or (Invoke-A05Local 'SELECT COUNT(*) FROM p03_probe WHERE extra IS NOT NULL' admincore_host) -ne '0'){throw 'Unsafe rollback'}
            Invoke-A05Local 'ALTER TABLE p03_probe DROP COLUMN extra' admincore_host
        }
        default {
            $mode=if($Action -eq 'WriteSample'){'--write'}else{'--read'}
            @{accounts=$accounts;api=$api}|ConvertTo-Json -Compress|node "$base/dual.cjs" $mode
        }
    }
    if((Invoke-A05Local "SELECT COUNT(*) FROM p03_probe WHERE id=9007199254740993 AND note='平台恢复验证'" admincore_host) -ne '1'){throw 'Sample mismatch'}
    "Platform03 revision $([int](Invoke-A05Local $column)+1) key and fields verified"
}finally{
    Pop-Location
    if($held){$mutex.ReleaseMutex()}
    $mutex.Dispose()
    $guard.Dispose()
}
