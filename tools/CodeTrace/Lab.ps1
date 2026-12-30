param([ValidateSet('New','Provision','Audit','Init','Empty','Refuse','Verify','StartDb','StopDb','Start','Stop','Browse','Check','Proof','Generate','Revoke','Restore','Disable','Enable','Switch','SwitchBack','Fail','Repair','Default')][string]$Action='Proof')
. "$PSScriptRoot/../../deploy/dev/common.ps1"
$lab=[IO.Path]::GetFullPath("$root/../Lab")
$state="$lab/proof.json"
. "$PSScriptRoot/../a01-install-v2/TrialNetwork.ps1"
function Get-FreePort([int]$Low,[int]$High){
    Get-TrialPort -Low $Low -High $High -Pair
}
if($Action -eq 'New'){
    if(Test-Path $state){throw 'Lab already exists'}
    $project='ct'+[guid]::NewGuid().ToString('N')
    $dir="$lab/$project"
    New-Item -ItemType Directory $dir | Out-Null
    & icacls $dir /inheritance:r /grant:r "$([Security.Principal.WindowsIdentity]::GetCurrent().Name):(OI)(CI)F" 'SYSTEM:(OI)(CI)F' | Out-Null
    foreach($name in 'mysql_root','migrate','app','log','admin','jwt','index','ctalpha','ctbeta','ctgamma','ctreader','ctother'){
        $bytes=if($name -like 'ct*'){12}else{32}
        New-LocalKey $dir $name $bytes
    }
    $env:TEST_SECRETS=$dir
    $env:TEST_PORT=Get-FreePort 38000 42000
    $networks=docker network ls -q
    $taken=docker network inspect $networks --format '{{range .IPAM.Config}}{{.Subnet}}{{end}}'
    $free=@(73..239 | ForEach-Object {"10.229.$_.0/28"} | Where-Object {$_ -notin $taken})
    if(!$free.Count){throw 'No free subnet'}
    (Get-Content "$PSScriptRoot/net.yaml" -Raw).Replace('10.229.73.0/28',$free[0]) | Set-Content "$dir/net.yaml" -Encoding ascii
    docker compose -p $project -f deploy/dev/isolated.yaml -f "$dir/net.yaml" up --pull never -d --wait --wait-timeout 120 db | Out-Host
    $proof=Get-DbProof $project db $env:TEST_PORT "$($project)_data"
    if((Read-Db $proof.id 'show databases') -join ',' -ne 'information_schema,mysql,performance_schema,sys'){throw 'Nonempty'}
    $proof | Add-Member -NotePropertyMembers @{api=(Get-FreePort 42010 44000);web=(Get-FreePort 44100 46000)}
    $proof | ConvertTo-Json | Set-Content $state
}
$p=Get-Content $state -Raw | ConvertFrom-Json
if($p.project -cnotmatch '^ct[a-f0-9]{32}$' -or $p.port -lt 38000 -or $p.port -gt 41999 -or $p.id -cnotmatch '^[0-9a-f]{64}$'){throw 'Ownership'}
$dir="$lab/$($p.project)"
$env:TEST_PORT=$p.port
$env:TEST_SECRETS=$dir
if($Action -eq 'StartDb'){
    $ct=docker inspect $p.id | ConvertFrom-Json | Select-Object -First 1
    if($ct.Config.Labels.'com.docker.compose.project' -ne $p.project -or $ct.State.Running){throw 'Unexpected container'}
    docker start $p.id | Out-Null
    for($i=0;$i -lt 90;$i++){
        $current=(docker inspect $p.id | ConvertFrom-Json)[0]
        if(!$current.State.Running){throw 'MySQL not running'}
        if($current.State.Health.Status -eq 'healthy'){break}
        Start-Sleep -Seconds 1
    }
}
$proof=Get-DbProof $p.project db $p.port "$($p.project)_data"
foreach($field in 'id','serverUuid','port','dataDirectory','volume','network','image'){if($p.$field -cne $proof.$field){throw 'Proof changed'}}
function Read-LabKey($name){ [IO.File]::ReadAllText("$dir/$name").Trim() }
function Invoke-LabSql($sql){ Read-Db $p.id $sql }
function Assert-Quiescent {
    if((Test-Path "$lab/api.pid") -or (Test-Path "$lab/web.pid")){throw 'Stop own application first'}
    $count=Invoke-LabSql "SELECT COUNT(*) FROM information_schema.processlist WHERE user IN ('ct_app','ct_log','ct_migrate');"
    if($count -ne '0'){throw 'Active connections'}
    Write-Host 'application and migration connections=0'
}
if($Action -in 'New','Provision'){
    if((Invoke-LabSql 'show databases') -join ',' -ne 'information_schema,mysql,performance_schema,sys'){throw 'Nonempty'}
    $q='CREATE DATABASE ct_main CHARACTER SET utf8mb4;CREATE DATABASE ct_log CHARACTER SET utf8mb4;'
    foreach($n in 'migrate','app','log'){
        $q+="CREATE USER 'ct_$n'@'%' IDENTIFIED BY '$(Read-LabKey $n)' REQUIRE SSL;"
    }
    $q+="GRANT ALL ON ct\_main.* TO 'ct_migrate'@'%';GRANT ALL ON ct\_log.* TO 'ct_migrate'@'%';GRANT SELECT, INSERT ON ct\_log.* TO 'ct_log'@'%';"
    try {Invoke-LabSql ($q.Replace('ct\_main','@@ct\_main@@').Replace('ct\_log','@@ct\_log@@').Replace('@@',[string][char]96)) 2>$null} catch {throw 'Lab grants failed'}
    Write-Host "new isolated MySQL, port=$($p.port) api=$($p.api) web=$($p.web)"
}
if($Action -in 'Init','Empty','Refuse','Verify'){
    if($Action -ne 'Verify'){Assert-Quiescent}
    dotnet tools/CodeTrace/bin/Release/net10.0/CodeTrace.dll $p.serverUuid $p.port $p.project $Action.ToLowerInvariant()
    if($Action -in 'Init','Empty'){
        $grant="GRANT SELECT ON ct_main.p0_schema_migration TO 'ct_app'@'%';GRANT SELECT ON ct_main.pub_g0_category TO 'ct_app'@'%';GRANT SELECT ON ct_main.pub_g0_command TO 'ct_app'@'%';"
        foreach($table in Invoke-LabSql "SELECT table_name FROM information_schema.tables WHERE table_schema='ct_main' AND LEFT(table_name,5)='base_';"){
            if($table -notmatch '^base_[a-z_]+$'){throw 'Table'}
            $grant+="GRANT SELECT ON ct_main.$table TO 'ct_app'@'%';"
        }
        $grant+="GRANT UPDATE ON ct_main.base_user TO 'ct_app'@'%';GRANT SELECT,INSERT,UPDATE ON ct_main.mkt_ct_case TO 'ct_app'@'%';GRANT SELECT,INSERT,UPDATE ON ct_main.mkt_ct_receipt TO 'ct_app'@'%';GRANT SELECT,INSERT ON ct_main.mkt_ct_event TO 'ct_app'@'%';"
        Invoke-LabSql $grant
    }
}
if($Action -eq 'StopDb'){
    Assert-Quiescent
    docker stop $p.id | Out-Null
    if((docker inspect --format '{{.State.Running}}' $p.id) -ne 'false'){throw 'Database running'}
    Write-Host 'Dedicated db stopped, volume retained'
}
if($Action -eq 'Proof'){Write-Host "Lab verified, port=$($p.port) api=$($p.api) web=$($p.web)"}
if($Action -in 'Start','Stop','Default'){. "$PSScriptRoot/Serve.ps1"}
if($Action -in 'Browse','Check','Revoke','Restore','Disable','Enable','Switch','SwitchBack','Fail','Repair'){. "$PSScriptRoot/Verify.ps1"}
if($Action -eq 'Generate'){
    $env:CT_API_PORT=$p.api
    Push-Location ui/zhontai.ui.admin.vue3
    try { pnpm.cmd run gen:api --code-trace } finally { Pop-Location }
}
if($Action -eq 'Audit'){. "$PSScriptRoot/Audit.ps1"}
