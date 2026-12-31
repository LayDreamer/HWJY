#requires -Version 7.2
param([ValidateSet('Init','Start','Stop','Collect','Check','Test','Browser','Gate','Upgrade','Restart','Verify','Accept','Capacity','Interrupt','Recovery','Quiesce','Related','Policy','Race','History')][string]$Action='Start',
    [ValidateRange(101,10000)][int]$Capacity=151,[switch]$EnableLocalMock)
$ErrorActionPreference='Stop'
if (!$EnableLocalMock -or (Get-Location).Path -ne [IO.Path]::GetFullPath("$PSScriptRoot/../..")) {throw 'Run in Source with -EnableLocalMock'}
if (@($env:ASPNETCORE_ENVIRONMENT,$env:DOTNET_ENVIRONMENT) | Where-Object { $_ -and $_ -ne 'Development' }) { throw 'Development only' }
$env:HWJY_G1_LAB_SLOT='r1'
if ($env:HWJY_G1_R2_CLONE -and ($env:HWJY_G1_R2_CLONE -cne 'isolated' -or $Action -notin 'Init','Check','Start','Stop','Quiesce','Verify','Upgrade')) {throw 'Unsupported restore operation'}
$env:HWJY_G103=$null
$Lab=$true
. "$PSScriptRoot/Local.ps1"
. "$PSScriptRoot/Provision.ps1"
. "$PSScriptRoot/Serve.ps1"
$profiles=Get-Content src/collectors/HWJY.Collector.Local/sandbox.json -Raw | ConvertFrom-Json
$mirror=($profiles | ConvertTo-Json -Depth 16 | ConvertFrom-Json)
foreach ($p in $mirror) {$p.alias='b_'+$p.alias; $p.database='hwjy_nd_mirror'}
$profiles=@($profiles)+@($mirror)+@([pscustomobject]@{alias='volume';database='hwjy_nd_volume';objects=@(@{name='Line'})},[pscustomobject]@{alias='bulk';database='hwjy_nd_volume';objects=@(@{name='Catgory'},@{name='Product'})})
if ($Action -eq 'History') { & "$PSScriptRoot/History.ps1" -EnableLocalMock; return }
if ($Action -eq 'Accept') {
    & "$PSScriptRoot/Accept.ps1"
    return
}
function Install-Sandbox {
    if (!$state.source.sandbox) {
        if ((Invoke-LocalSql source "SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name='hwjy_nd_sandbox'") -ne '0') {throw 'Unknown source'}
        $sql=Get-Content database/mysql/g1-local/sandbox.sql -Raw
        $sql+="USE hwjy_nd_sandbox;"
        for ($i=1;$i -le $Capacity;$i++) {
            $sql+="INSERT INTO SheetDetail(id,company_id,sheet_id,product_id,code,batchno,count,pack_level,pack_rate,io_time) VALUES (10000+$i,7307,1,1,'LAB-B$i','B1',1,'box','4','2026-12-01');"
        }
        Invoke-LocalSql source $sql
        $state.source.sandbox=$true
        Save-LocalState
    }
    if (!$state.source.mirror) {
        Invoke-LocalSql source (Get-Content database/mysql/g1-local/mirror.sql -Raw)
        $state.source.mirror=$true
        Save-LocalState
    }
    Invoke-LocalSql source "CREATE TABLE IF NOT EXISTS hwjy_nd_volume.Catgory LIKE hwjy_nd_mirror.Catgory; CREATE TABLE IF NOT EXISTS hwjy_nd_volume.Product LIKE hwjy_nd_mirror.Product;"
    foreach ($profile in $profiles) {
        $read="g1_$($profile.alias)_read"
        $agent="g1_$($profile.alias)_agent"
        foreach ($key in $read,$agent) {
            if (!(Test-Path "$homeDir/$key.key")) {
                [IO.File]::WriteAllText("$homeDir/$key.key",[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24)))
            }
        }
        $grants=(New-LocalAccount $read).Replace('CREATE USER ','CREATE USER IF NOT EXISTS ')
        foreach ($obj in $profile.objects) {
            $grants+="GRANT SELECT ON $($profile.database).$($obj.name) TO '$read'@'%';"
        }
        if ($profile.alias -eq 'redeem') { $grants+="GRANT SELECT(id,company_id,code,prize_id) ON hwjy_nd_sandbox.Winner TO '$read'@'%';" }
        Invoke-LocalSql source $grants
        $grants=(New-LocalAccount $agent).Replace('CREATE USER ','CREATE USER IF NOT EXISTS ')
        foreach ($proc in 'claim','stage','renew','publish','fail') {
            $grants+="GRANT EXECUTE ON PROCEDURE hwjy_g1_capture.sp_nd_$proc TO '$agent'@'%';"
        }
        Invoke-LocalSql ods $grants
    }
    $state.source.uuid | Set-Content "$homeDir/sandbox.ready" -Encoding ascii
    $env:HWJY_G103='isolated-v3'
    Invoke-LocalSql main "GRANT CREATE TEMPORARY TABLES, CREATE VIEW, SHOW VIEW ON ``hwjy\_g1\_main``.* TO 'g1_migrate'@'%';"
    Invoke-LocalSql ods "GRANT SET_ANY_DEFINER ON *.* TO 'g1_migrate'@'%';"
    try {Invoke-G1 @('upgrade')} finally {
        Invoke-LocalSql ods "REVOKE SET_ANY_DEFINER ON *.* FROM 'g1_migrate'@'%';"
        Invoke-LocalSql main "REVOKE CREATE TEMPORARY TABLES, CREATE VIEW, SHOW VIEW ON ``hwjy\_g1\_main``.* FROM 'g1_migrate'@'%';"}
    $restoreGrants="GRANT SELECT,INSERT,UPDATE ON hwjy_g1_capture.int_nd_guard TO 'g1_center'@'%';"
    $restoreGrants+="GRANT SELECT,INSERT,UPDATE(revision) ON hwjy_g1_capture.int_nd_floor TO 'g1_center'@'%'; GRANT SELECT,INSERT ON hwjy_g1_capture.int_nd_permit TO 'g1_center'@'%';"
    foreach ($a in @('product','activity','synthetic')+@($profiles.alias)) {
        $restoreGrants+="GRANT EXECUTE ON PROCEDURE hwjy_g1_capture.sp_nd_publish TO 'g1_$($a)_agent'@'%';"
    }
    Invoke-LocalSql ods $restoreGrants
    $sql="GRANT SELECT ON hwjy_g1_main.v_nd_fact TO 'g1_query'@'%','g1_govern'@'%'; GRANT SELECT ON hwjy_g1_main.int_nd_access TO 'g1_query'@'%','g1_govern'@'%'; GRANT SELECT,INSERT,UPDATE,DELETE ON hwjy_g1_main.std_nd_rebuild TO 'g1_govern'@'%'; GRANT SELECT ON hwjy_g1_main.std_nd_rebuild TO 'g1_query'@'%';"
    $sql+="GRANT SELECT ON hwjy_g1_main.int_nd_duty TO 'g1_query'@'%','g1_govern'@'%';"
    foreach ($tab in 'int_nd_policy_log','mdm_nd_effect','int_nd_policy','int_nd_roster','int_nd_plan','int_nd_setting','int_nd_task','int_nd_command','std_nd_fact','std_nd_slice','mdm_nd_link') {
        $sql+="GRANT SELECT ON hwjy_g1_main.$tab TO 'g1_query'@'%','g1_govern'@'%';"
        $sql+="GRANT INSERT ON hwjy_g1_main.$tab TO 'g1_govern'@'%';"
        if ($tab -in 'int_nd_plan','int_nd_policy','mdm_nd_link','int_nd_task','int_nd_setting') {$sql+="GRANT UPDATE ON hwjy_g1_main.$tab TO 'g1_govern'@'%';"}
    }
    $sql+="GRANT UPDATE(visible,result_ref) ON hwjy_g1_main.std_projection_applied TO 'g1_govern'@'%';"
    Invoke-LocalSql main $sql
    Invoke-LocalSql ods "GRANT SELECT,UPDATE(profile,profile_ref,profile_ver) ON hwjy_g1_capture.int_source_object TO 'g1_center'@'%'; GRANT SELECT ON hwjy_g1_capture.int_run TO 'g1_center'@'%';"
    Invoke-LocalSql main "GRANT INSERT ON hwjy_g1_main.pub_worker_lease TO 'g1_govern'@'%';"
    $state.main.extended=$true
    Save-LocalState
}
if ($Action -eq 'Gate') {
    $proof="$runtime/../Docker/server.uuid"
    if (!(Test-Path $proof)) {
        $known=[IO.Path]::GetFullPath("$PSScriptRoot/../../../../Runtime/Docker/server.uuid")
        if (!(Test-Path $known) -or (Get-Content $known -Raw).Trim() -notmatch '^[a-f0-9-]{36}$') {throw 'Missing retained server identity'}
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($proof)) | Out-Null
        Copy-Item -LiteralPath $known -Destination $proof
    }
    $compose="$runtime/../Docker/compose.yaml"
    if (!(Test-Path $compose)) {
        # Only copy the reviewed Compose descriptor (file references only), never the referenced secret.
        $template=[IO.Path]::GetFullPath("$PSScriptRoot/../../../../Runtime/Docker/compose.yaml")
        if ((Get-FileHash $template).Hash -ne 'DEE5532A5884C60A13CE35AFEE9565CE9BE6881CC69DEECF76EBDA044755DCAC') {throw 'Unknown offline descriptor'}
        Copy-Item -LiteralPath $template -Destination $compose
    }
    & "$PSScriptRoot/Run.ps1" -Action Gate -OfflineReference; return }
if ((Test-Path $stateFile) -and !(Test-Path "$homeDir/sandbox.ready")) {throw 'Existing stack is not a verified G103 installation'}
$fresh=!(Test-Path $stateFile)
if ($Action -eq 'Init') {
    if ($instance.Name -and (Test-Path $stateFile)) {throw 'Use Start for an existing instance'}
    & dotnet build src/ZhonTai.sln -c Release -m:1 -nodeReuse:false --tl:off
    if ($LASTEXITCODE) {throw 'Build failed'}
    if (!(Test-Path $stateFile)) {
        & "$PSScriptRoot/Run.ps1" -Lab -EnableLocalMock -Action Init
        & "$PSScriptRoot/Run.ps1" -Lab -EnableLocalMock -Action Demo
    }
}
Open-LocalStack -Resume:($Action -in 'Init','Start','Restart','Quiesce')
Set-LocalEnvironment
if (!$fresh -and (Get-Content "$homeDir/sandbox.ready" -Raw).Trim() -cne $state.source.uuid) {throw 'Wrong G103 installation'}
if ($Action -in 'Init','Upgrade') {Install-Sandbox}
if (!$state.main.extended) {throw 'Initialize sandbox first'}
$env:HWJY_G103='isolated-v3'
if ($Action -eq 'Upgrade') {return}
if ($Action -eq 'Check') {return}
if ($Action -eq 'Verify') {
    foreach ($server in 'ods','main') {
        $db=if ($server -eq 'ods') {'hwjy_g1_capture'} else {'hwjy_g1_main'}
        $queries=Get-Content -LiteralPath "database/mysql/g1-local/verify.$server.sql" -Raw -Encoding UTF8
        if ($server -eq 'main') {
            $queries+="`nSELECT 'main.editions',NOT EXISTS(SELECT 1 FROM std_nd_slice s WHERE s.row_count<>(SELECT COUNT(*) FROM std_nd_fact f WHERE f.org_id=s.org_id AND f.object_id=s.object_id AND f.scope_version_id=s.material_round));"
            $queries+="`nSELECT 'main.reuse',EXISTS(SELECT 1 FROM std_nd_slice WHERE material_round<>scope_version_id) AND NOT EXISTS(SELECT 1 FROM std_nd_slice s JOIN std_nd_fact f ON f.org_id=s.org_id AND f.object_id=s.object_id AND f.scope_version_id=s.scope_version_id WHERE s.material_round<>s.scope_version_id);"
            # Preserve the existing baseline check over its 12 original API IDs. Verify all 27 separately.
            $queries=$queries.Replace("WHERE a.Path LIKE","WHERE a.Id BETWEEN 726122800000200 AND 726122800000211 AND a.Path LIKE")
            $queries+="`nSELECT 'main.routes',COUNT(*)=27 FROM base_api a JOIN base_permission_api p ON p.ApiId=a.Id JOIN base_permission m ON m.Id=p.PermissionId AND m.Enabled=1 AND m.IsDeleted=0 WHERE a.Path LIKE '/api/admin/nanda/%' AND a.Enabled=1 AND a.IsDeleted=0 AND a.EnabledParams=0 AND a.EnabledResult=0;"
            $queries+="`nSELECT 'main.effects',NOT EXISTS(SELECT 1 FROM mdm_nd_link l LEFT JOIN mdm_nd_effect e ON e.application=l.id WHERE (l.valid_from IS NULL)<>(e.revision IS NULL));"
            $queries+="`nSELECT 'main.grants',NOT EXISTS(SELECT 1 FROM int_nd_access a LEFT JOIN int_nd_policy p ON p.alias_name=a.alias_name AND p.instance_name=a.instance_name AND p.company_id=a.company_id AND p.org_id=a.org_id WHERE p.revision IS NULL);"
            $queries+="`nSELECT 'main.link',NOT EXISTS(SELECT 1 FROM mdm_nd_link WHERE creator=reviewer OR valid_to<=valid_from);"
        } else {
            $queries+="`nSELECT 'capture.profiles',COUNT(*)=40 FROM int_source_object WHERE id BETWEEN 401 AND 440 AND enabled=1 AND scope_key='7307';"
        }
        $checks=@(Invoke-LocalSql $server $queries g1_migrate $db)
        if ($checks.Count -ne @($queries -split "`n" | Where-Object { $_ -cmatch '^SELECT ' }).Count) {throw "Incomplete $server verification"}
        foreach ($check in $checks) {
            if ($check -cnotmatch '^([a-z.-]+)\s+1$') {throw "Failed $server check: $check"}
            Write-Host "$($Matches[1]) PASS"
        }
        Invoke-LocalSql $server 'SELECT Version,Checksum,Status FROM p0_schema_migration ORDER BY Version' g1_migrate $db
    }
    Invoke-LocalSql ods "SELECT s.object_name,r.round_id,r.row_count,r.added,r.changed,r.absent,TIMESTAMPDIFF(MICROSECOND,r.started_at,r.published_at) FROM int_source_object s JOIN int_checkpoint c ON s.id=c.source_object_id JOIN int_run r ON r.id=c.scope_version_id WHERE s.id BETWEEN 401 AND 440 ORDER BY s.id" g1_ods_query hwjy_g1_capture
    Invoke-LocalSql main "EXPLAIN SELECT row_id FROM std_nd_fact WHERE org_id=726122800001001 AND scope_version_id=(SELECT MAX(scope_version_id) FROM std_nd_fact WHERE object_id=414) AND object_id=414 ORDER BY row_id LIMIT 20" g1_query hwjy_g1_main
    Invoke-LocalSql source "EXPLAIN SELECT id FROM SheetDetail WHERE company_id=7307 AND id>2 ORDER BY id LIMIT 64" g1_flow_read hwjy_nd_sandbox
    $pairs=@(Invoke-LocalSql ods "SELECT CONCAT_WS('/',projector_id,scope_version_id,projector_version,mapping_version,subject_key,MD5(CAST(inputs AS CHAR))) FROM int_projection_work WHERE confirmed_at IS NOT NULL ORDER BY 1" g1_ods_query hwjy_g1_capture)
    $applied=@(Invoke-LocalSql main "SELECT CONCAT_WS('/',projector_id,scope_version_id,projector_version,mapping_version,subject_key,MD5(CAST(inputs AS CHAR))) FROM std_projection_applied ORDER BY 1" g1_query hwjy_g1_main)
    if (!$pairs.Count -or ($pairs -join ',') -cne ($applied -join ',')) {throw 'Projection ledger mismatch'}
    if ((Invoke-LocalSql main "SELECT COUNT(*) FROM int_nd_task WHERE state NOT IN ('Done','Cancelled')" g1_query hwjy_g1_main) -ne '0') {throw 'Unclosed tasks'}
    Write-Host "Five-key and input reconciliation PASS count=$($pairs.Count)"
    Invoke-G1 @('verify')
    return
}

function Stop-SandboxWorker {
    $identity="$homeDir/worker.pid.json"
    if (!(Test-Path $identity)) {return}
    $record=Get-Content $identity -Raw | ConvertFrom-Json
    $process=Get-Process -Id $record.pid -ErrorAction SilentlyContinue
    if (!$process) {return}
    if ($process.StartTime.ToUniversalTime().Ticks.ToString() -ne $record.start -or $record.tag -ne $state.tag) {throw 'Worker ownership'}
    [IO.File]::WriteAllText("$homeDir/stop-$($process.Id)-$($record.start)",'shutdown')
    if (!$process.WaitForExit(90000)) {throw 'Worker still owns task'}
}
function Start-SandboxWorker {
    $identity="$homeDir/worker.pid.json"
    if (Test-Path $identity) {
        $record=Get-Content $identity -Raw | ConvertFrom-Json
        $process=Get-Process -Id $record.pid -ErrorAction SilentlyContinue
        if ($process -and $process.StartTime.ToUniversalTime().Ticks.ToString() -eq $record.start -and $record.tag -eq $state.tag) {return}
    }
    $process=Start-Process dotnet -ArgumentList 'tools/Hwjy.G1/bin/R1/Release/net10.0/Hwjy.G1.dll','--worker' -WorkingDirectory $PWD -PassThru -WindowStyle Hidden -RedirectStandardOutput "$homeDir/worker.out" -RedirectStandardError "$homeDir/worker.err"
    @{pid=$process.Id;start=$process.StartTime.ToUniversalTime().Ticks.ToString();tag=$state.tag} | ConvertTo-Json | Set-Content $identity
    Start-Sleep 2
    if ($process.HasExited) {throw 'Worker startup failed'}
}
if ($Action -in 'Stop','Restart','Browser','Test','Quiesce','Capacity','Interrupt','Recovery','Related','Policy','Race') {
    Stop-SandboxWorker
    foreach ($component in 'Api','Web') { if (Test-Path "$homeDir/$component.pid.json") {Stop-LocalComponent $component} }
    if ($Action -eq 'Stop') {
        $failures=@()
        foreach ($server in 'main','ods','source') {
            Confirm-LocalServer $server
            $id=$state[$server].id
            $null=Invoke-Engine stop --timeout 90 $id
            $end=Invoke-Engine inspect --format '{{.Id}} {{.State.Status}} {{.State.ExitCode}} {{.State.OOMKilled}}' $id
            if ($end -cne "$id exited 0 false") { $failures+=$server }
            else { Write-Host "$server shutdown verified, exit=0" }
        }
        if ($failures.Count) { throw "Abnormal shutdown: $($failures -join ', ')" }
        return
    }
}
if($Action -eq 'Quiesce') {return}
if($Action -eq 'Race') {
    $env:HWJY_G1_INTEGRATION='isolated-lab'
    Invoke-G1 @('race-test')
    return
}
if($Action -eq 'Policy') {Invoke-G1 @('policy-test');return}
if($Action -eq 'Related') {& "$PSScriptRoot/RelatedCapacity.ps1"; return}
if($Action -eq 'Capacity') {& "$PSScriptRoot/Capacity.ps1"; return}
if($Action -eq 'Interrupt') {& "$PSScriptRoot/Interrupt.ps1"; return}
if($Action -eq 'Recovery') {
    $tag=[guid]::NewGuid().ToString('N')
    & "$PSScriptRoot/Recovery.ps1" Backup $tag
    & "$PSScriptRoot/Recovery.ps1" Restore $tag
    return
}
if ($Action -in 'Init','Collect') {
    Invoke-G1 @('preflight')
    $job='full-'+[guid]::NewGuid().ToString('N')
    foreach ($profile in $profiles | Where-Object { $_.alias -notin 'volume','bulk' }) {Invoke-G1 @('capture',$profile.alias,$job)}
    return
}
if ($Action -eq 'Test') {
    $initial=Invoke-LocalSql ods "SELECT MIN(round_id) FROM hwjy_g1_capture.int_run WHERE source_object_id=401 AND state='Published'"
    if ((Invoke-LocalSql ods "SELECT COUNT(*) FROM hwjy_g1_capture.int_run WHERE source_object_id=401 AND state='Published'") -lt 2) {
        Invoke-G1 @('capture','master',('baseline-'+[guid]::NewGuid().ToString('N')))
    }
    Invoke-G1 @('restore','master',"$initial")
    & "$PSScriptRoot/Test.ps1"
    $env:HWJY_G1_INTEGRATION='isolated-lab'
    dotnet test src/modules/admin/ZhonTai.Admin.Tests -c Release --no-build --no-restore --filter 'G103=MySql' --logger "trx;LogFileName=sandbox-$([guid]::NewGuid()).trx" --results-directory $homeDir
    if ($LASTEXITCODE) {throw 'Scope tests failed'}
    return
}
if ($Action -eq 'Browser') {
    $env:HWJY_G1_BROWSER='isolated-lab'
    $env:NODE_PATH="$env:USERPROFILE/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules"
    try {
        Start-LocalComponent Api
        Start-LocalComponent Web
        Start-SandboxWorker
        $outputs=@('src/api/g1/Nanda.ts','src/api/g1/data-contracts.ts')
        Push-Location ui/zhontai.ui.admin.vue3
        try {
            $before=@($outputs | ForEach-Object { (Get-FileHash $_).Hash })
            node gen/g1.mjs
            if ($LASTEXITCODE -or ($before -join ',') -ne (@($outputs | ForEach-Object { (Get-FileHash $_).Hash }) -join ',')) {throw 'Generated API mismatch'}
            Write-Host 'OpenAPI regenerated 27 endpoints and both clients identical'
        } finally {Pop-Location}
        node tools/g1/browser.cjs --sandbox
        if ($LASTEXITCODE) {throw 'Browser failed'}
    } finally {
        Stop-SandboxWorker
        foreach ($component in 'Api','Web') {if (Test-Path "$homeDir/$component.pid.json") {Stop-LocalComponent $component}}
    }
    return
}
if ($env:HWJY_G1_BROWSER -cne 'isolated-lab' -or !$instance.Name) { $env:HWJY_G1_BROWSER=$null }
Start-LocalComponent Api
Start-LocalComponent Web
Start-SandboxWorker
