param([Parameter(Mandatory)][ValidateSet('capacity','recovery','pipeline')]$Mode,
 [Parameter(Mandatory)][string]$Assembly,[Parameter(Mandatory)][string]$Evidence)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
$batch="hwjy_g103_"+[guid]::NewGuid().ToString('N').Substring(0,12)
if($Mode -eq 'pipeline'){
    $batch="hwjy_c02_"+[guid]::NewGuid().ToString('N').Substring(0,12)
    $env:G103_MAIN_APP=[guid]::NewGuid().ToString('N')
}
$ids=@{}
$net=$null
$record=Join-Path $Evidence "$batch.log"
function Write-Evidence([string]$event) {
    "$(Get-Date -Format o) $event" | Tee-Object -FilePath $record -Append
}
function Confirm-TestContainer([string]$id,[string]$role) {
    $c=(docker inspect $id | ConvertFrom-Json)[0]
    if($c.Id -ne $id -or $c.Name -ne "/$batch-$role" -or $c.Config.Labels.batch -ne $batch -or
       $c.HostConfig.Tmpfs.'/var/lib/mysql' -notmatch 'size=' -or
       @($c.Mounts|Where-Object Type -ne 'tmpfs').Count -or
       $c.NetworkSettings.Networks.$batch.NetworkID -ne $net){throw 'identity'}
}
Write-Evidence "HWJY-G1-READY-03 $Mode synthetic disposable, docker run, no compose, 2 tmpfs. SHA=$((Get-FileHash $Assembly).Hash)"
Write-Evidence "before containers=$(@(docker ps -aq).Count) volumes=$(@(docker volume ls -q).Count) networks=$(@(docker network ls -q).Count)"
docker ps --format '{{.Names}} {{.Ports}} {{.Status}}' | Add-Content $record
try {
    $net=docker network create --label "batch=$batch" --label hwjy=G103 $batch
    Write-Evidence "network $net"
    foreach($role in 'SRC','ODS'){
        $image=if($role -eq 'SRC'){'mysql:5.7.44'}else{'mysql:8.4.11'}
        $size=if($role -eq 'SRC'){'600m'}elseif($Mode -eq 'pipeline'){'2200m'}else{'1350m'}
        $hostName="$batch-$role".Replace('_','-').ToLower()
        $env:MYSQL_ROOT_PASSWORD=[guid]::NewGuid().ToString('N')
        [Environment]::SetEnvironmentVariable("G103_${role}_ROOT",$env:MYSQL_ROOT_PASSWORD)
        [Environment]::SetEnvironmentVariable("G103_${role}_APP",[guid]::NewGuid().ToString('N'))
        [Environment]::SetEnvironmentVariable("G103_${role}_HOST",$hostName)
        $limit=if($Mode -eq 'pipeline' -and $role -eq 'ODS'){'3000m'}else{'1900m'}
        $id=docker run -d --pull never --name "$batch-$role" --hostname $hostName --network $batch --cpus 1 --memory $limit --label hwjy=G103 --label "batch=$batch" --label "purpose=$Mode" --label disposable=true --tmpfs "/var/lib/mysql:rw,size=$size" -p 127.0.0.1::3306 -e MYSQL_ROOT_PASSWORD -e 'MYSQL_ROOT_HOST=%' $image --skip-log-bin --innodb-buffer-pool-size=96M --innodb-flush-log-at-trx-commit=2
        if($id -notmatch '^[a-f0-9]{64}$'){throw 'id'}
        $ids[$role]=$id
        Write-Evidence "$role $id $image tmpfs $size"
        Confirm-TestContainer $id $role
        $port=docker port $id 3306/tcp
        if($port -notmatch '^127\.0\.0\.1:(\d+)$'){throw 'port'}
        [Environment]::SetEnvironmentVariable("G103_$role",$Matches[1])
        Write-Evidence "$role $port"
    }
    foreach($id in $ids.Values){
        $ready=$false
        for($i=0;$i -lt 100;$i++){
            $state=docker inspect $id --format '{{.State.Status}}'
            if($state -ne 'running'){throw $state}
            $server=docker logs $id 2>&1 | Select-String 'ready for connections.*port: 3306|port: 3306 .*MySQL'
            if($server){$ready=$true;break}
            Start-Sleep -Milliseconds 700
        }
        if(!$ready){throw 'startup timeout'}
    }
    $env:G103_OUTPUT=Join-Path $Evidence $batch
    if($Mode -eq "recovery"){New-Item -ItemType Directory $env:G103_OUTPUT|Out-Null}
    foreach($role in $ids.Keys){
        $id=$ids[$role]
        Confirm-TestContainer $id $role
        $identity=docker exec $id sh -c 'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysql -uroot -N -e "SELECT @@server_uuid,@@hostname,@@port,@@datadir,CURRENT_USER(); SHOW DATABASES"'
        $server=$identity[0].Split([char]9)
        if($server[0] -notmatch '^[a-f0-9-]{36}$' -or $server[1] -ne [Environment]::GetEnvironmentVariable("G103_${role}_HOST") -or
           $server[2] -ne '3306' -or $server[3] -ne '/var/lib/mysql/' -or $server[4] -ne 'root@localhost' -or
           ($identity[1..4] -join ',') -ne 'information_schema,mysql,performance_schema,sys' -or $identity.Count -ne 5){throw 'nonempty or identity'}
        Write-Evidence "$role $($identity[0]) empty"
    }
    Write-Evidence 'start'
    $PSNativeCommandUseErrorActionPreference=$false
    dotnet $Assembly $Mode 2>&1 | Tee-Object "$Evidence/$batch-$Mode.txt"
    $code=$LASTEXITCODE
    if($code -ne 0){Write-Evidence "exit $code";throw "lab failure $code"}
    Write-Evidence "exit $code"
}
finally {
    $PSNativeCommandUseErrorActionPreference=$false
    $missingEvidence=$false
    foreach($role in $ids.Keys){
        $id=$ids[$role]
        Confirm-TestContainer $id $role
        docker inspect --size --format '{{.Id}} rw={{.SizeRw}} image={{.Image}} mounts={{json .Mounts}}' $id | Add-Content $record
        if($LASTEXITCODE){$missingEvidence=$true}
        docker exec $id df -k /var/lib/mysql | Add-Content $record
        if($LASTEXITCODE){$missingEvidence=$true}
        docker exec $id sh -c 'cat /sys/fs/cgroup/memory.peak || true' | Add-Content $record
        if($LASTEXITCODE){$missingEvidence=$true}
        docker exec $id sh -c 'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysql -uroot -N -e "SELECT COUNT(*) FROM information_schema.processlist WHERE id<>connection_id() AND user NOT IN (0x6576656E745F7363686564756C6572)"' | ForEach-Object {
            Write-Evidence "sessions $role $_"
            if($_ -ne '0'){throw 'connections'}
        }
        if($LASTEXITCODE){throw 'sessions'}
        docker stop --timeout 35 $id | Add-Content $record
        if($LASTEXITCODE -or (docker inspect -f '{{.State.Status}}' $id) -ne 'exited'){throw 'stop'}
        if((docker rm $id) -ne $id){throw 'remove'}
        Write-Evidence "removed $id"
    }
    if($net){
        $n=(docker network inspect $net | ConvertFrom-Json)[0]
        if($n.Id -ne $net -or $n.Labels.batch -ne $batch -or $n.Name -ne $batch -or @($n.Containers.psobject.Properties).Count){throw 'network'}
        docker network rm $net | Add-Content $record
        if($LASTEXITCODE){throw 'network removal failed'}
    }
    Write-Evidence "after containers=$(@(docker ps -aq).Count) volumes=$(@(docker volume ls -q).Count) networks=$(@(docker network ls -q).Count)"
    docker ps --format '{{.Names}} {{.Status}}' | Add-Content $record
    if($LASTEXITCODE -or $missingEvidence){throw 'incomplete isolation evidence'}
}
