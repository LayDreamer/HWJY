#requires -Version 7.2
param([switch]$EnableLocalMock)
$ErrorActionPreference='Stop'
if(!$EnableLocalMock -or $env:HWJY_FORMAL_PROFILE -or (Get-Location).Path -ne [IO.Path]::GetFullPath("$PSScriptRoot/../..")) {throw 'Local only'}
$env:HWJY_G1_LAB_SLOT='r1'
$tag=[guid]::NewGuid().ToString('N')
$env:MYSQL_ROOT_PASSWORD=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
$env:MYSQL_PWD=$env:MYSQL_ROOT_PASSWORD
$env:HWJY_SECRET_HISTORY=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
function Invoke-HistorySql([string]$Statement) {
    $result=$Statement | docker --context desktop-linux exec -i -e MYSQL_PWD $cid mysql -uroot -BN --default-character-set=utf8mb4 2>$null
    if($LASTEXITCODE){throw 'History SQL failed'}
    return $result
}
try {
    $endpoint=docker --context desktop-linux context inspect desktop-linux --format '{{.Endpoints.docker.Host}}'
    if($env:DOCKER_HOST -or $endpoint -ne 'npipe:////./pipe/dockerDesktopLinuxEngine'){throw 'Local Docker Desktop only'}
    $cid=docker --context desktop-linux run --pull never -d --rm --label "hwjy.history=$tag" --memory 640m -p 127.0.0.1::3306 -e MYSQL_ROOT_PASSWORD mysql:5.7.44 --character-set-server=utf8mb4 --collation-server=utf8mb4_bin
    if($LASTEXITCODE -or $cid -notmatch '^[a-f0-9]{64}$'){throw 'History environment unavailable'}
    $binding=docker --context desktop-linux port $cid 3306/tcp
    if($binding -notmatch '^127\.0\.0\.1:(\d+)$'){throw 'History binding'}
    $port=[int]$Matches[1]
    for($i=0;$i -lt 35;$i++) {
        $uuid=docker --context desktop-linux exec -e MYSQL_PWD $cid mysql -uroot '--host=127.0.0.1' -BN -e 'SELECT @@server_uuid' 2>$null
        if ($LASTEXITCODE -eq 0 -and $uuid -match '^[a-f0-9-]{36}$'){break}
        Start-Sleep 1
    }
    if($i -eq 35){throw 'History not ready'}
    Invoke-HistorySql (Get-Content database/mysql/experiments/collection/access/history.sql -Raw)
    Invoke-HistorySql (Get-Content database/mysql/experiments/collection/access/history.fixture.sql -Raw)
    $shape=Invoke-HistorySql "SELECT COUNT(DISTINCT TABLE_NAME),COUNT(*),(SELECT COUNT(DISTINCT TABLE_NAME,INDEX_NAME) FROM information_schema.statistics WHERE TABLE_SCHEMA='hwjy_nd_history') FROM information_schema.columns WHERE TABLE_SCHEMA='hwjy_nd_history'"
    if($shape -ne "40`t516`t84"){throw 'History structure mismatch'}
    Write-Host "History $uuid $shape"
    $profile=Get-Content src/collectors/HWJY.Collector.Local/formal.disabled.json -Raw | ConvertFrom-Json -AsHashtable
    $profile.enabled=$true
    $profile.organization=8201
    $profile.approval='REHEARSAL'
    $profile.connections=@($profile.connections | Where-Object database -eq source)
    foreach($s in $profile.sources){
        $s.database='hwjy_nd_history'
        $s.company=8308
        foreach($k in @($s.roster.Keys)){$s.roster[$k]=@(1)}
        if($s.group -eq 'redeem'){$s.roster['t_activity_user']=@(1..299)}
        $b=$profile.connections | Where-Object role -eq "g1_$($s.alias)_read"
        $b.host='127.0.0.1'
        $b.port=$port
        $b.database=$s.database
        $b.user=$b.role
        $b.serverId=$uuid
        $b.accountHost='%'
        $b.secretRef='HWJY_SECRET_HISTORY'
        $sql="CREATE USER '$($b.user)'@'%' IDENTIFIED BY '$env:HWJY_SECRET_HISTORY' REQUIRE SSL;"
        foreach($name in $s.objects.Keys){$sql+="GRANT SELECT ON hwjy_nd_history.$name TO '$($b.user)'@'%';"}
        Invoke-HistorySql $sql
    }
    $profile | ConvertTo-Json -Depth 15 -Compress | dotnet tools/Hwjy.G1/bin/R1/Release/net10.0/Hwjy.G1.dll history
    if($LASTEXITCODE){throw 'History checks failed'}
    $digits='(SELECT 0 n UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9)'
    Invoke-HistorySql "USE hwjy_nd_history; INSERT INTO Distributer(id,company_id,``delete``)
        SELECT n,8308,0 FROM (SELECT 2+a.n+10*b.n+100*c.n+1000*d.n+10000*e.n n FROM $digits a CROSS JOIN $digits b CROSS JOIN $digits c CROSS JOIN $digits d CROSS JOIN $digits e) x WHERE n<=50000; ANALYZE TABLE Distributer;"
    $profile | ConvertTo-Json -Depth 15 -Compress | dotnet tools/Hwjy.G1/bin/R1/Release/net10.0/Hwjy.G1.dll pressure
    if($LASTEXITCODE){throw 'Budget did not reject'}
} finally {
    $env:MYSQL_ROOT_PASSWORD=$null
    $env:MYSQL_PWD=$null
    $env:HWJY_SECRET_HISTORY=$null
    if($cid -match '^[a-f0-9]{64}$' -and (docker --context desktop-linux inspect -f '{{index .Config.Labels "hwjy.history"}}' $cid) -eq $tag){
        $null=docker --context desktop-linux stop --timeout 90 $cid
    }
}
