# Invoked only after all three Docker identities have been proved by Local.ps1.
param([ValidateSet('Backup','Restore')]$Mode,[ValidatePattern('^[a-z0-9-]+$')]$Label)
$ErrorActionPreference='Stop'
if (!$r1 -or !$Label -or !$state.ready) {throw 'R1 only'}
$folder="$homeDir/backup-$Label"
if ($Mode -eq 'Backup') {
    if (Test-Path $folder) {throw 'Snapshot already exists'}
    New-Item -ItemType Directory $folder | Out-Null
}
foreach ($server in 'main','ods') {
    Confirm-LocalServer $server
    $database=if ($server -eq 'main') {'hwjy_g1_main'} else {'hwjy_g1_capture'}
    $file="$folder/$server.sql"
    $summary=if ($server -eq 'main') {
        "SELECT COUNT(*),BIT_XOR(CRC32(CONCAT_WS('/',projector_id,scope_version_id,projector_version,mapping_version,subject_key,inputs))) FROM std_projection_applied;
         SELECT COUNT(*),BIT_XOR(CRC32(CONCAT_WS('/',alias_name,enabled,page_size,timeout_sec,retries,version_no))) FROM int_nd_setting;
         SELECT COUNT(*),BIT_XOR(CRC32(CONCAT_WS('/',object_id,row_id,scope_version_id,fields_json))) FROM std_nd_fact;
         SELECT COUNT(*),BIT_XOR(CRC32(CONCAT_WS('/',object_id,scope_version_id,material_round,input_id,row_count,proof))) FROM std_nd_slice;
         SELECT COUNT(*),BIT_XOR(CRC32(CONCAT_WS('/',alias_name,org_id,company_id,instance_name,enabled,revision,minimum_version))) FROM int_nd_policy;
         SELECT COUNT(*) FROM v_nd_fact;"
    } else {
        "SELECT COUNT(*),BIT_XOR(CRC32(CONCAT_WS('/',source_object_id,scope_version_id,publish_seq))) FROM int_checkpoint;
         SELECT COUNT(*),BIT_XOR(CRC32(CONCAT_WS('/',projector_id,scope_version_id,projector_version,mapping_version,subject_key,inputs,state))) FROM int_projection_work;
         SELECT COUNT(*),BIT_XOR(CRC32(CONCAT_WS('/',scope_version_id,source_key,digest))) FROM ods_observation;
         SELECT COUNT(*),BIT_XOR(CRC32(CONCAT_WS('/',instance_name,org_id,company_id,alias_name,revision))) FROM int_nd_floor;
         SELECT COUNT(*),BIT_XOR(CRC32(CONCAT_WS('/',round_id,attempt_no,task_key,task_fence,worker_epoch,revision,claim_token,profile_ref))) FROM int_nd_permit;
         SELECT COUNT(*) FROM v_nd_history WHERE change_kind<>'AbsentObserved' AND SHA2(typed_payload,256)<>digest;"
    }
    $env:MYSQL_PWD=Read-Secret "$server-root"
    try {
        if ($Mode -eq 'Backup') {
            Invoke-LocalSql $server $summary root $database | Set-Content "$file.count"
            $dump=Start-Process docker -WindowStyle Hidden -Wait -PassThru -ArgumentList @('--context','desktop-linux','exec','-e','MYSQL_PWD',$state[$server].id,'mysqldump','-uroot','--single-transaction','--hex-blob','--routines','--no-tablespaces','--set-gtid-purged=OFF','--databases',$database) -RedirectStandardOutput $file -RedirectStandardError "$file.err"
            if ($dump.ExitCode -or !(Get-Item $file).Length) {throw 'Backup failed'}
            (Get-FileHash $file).Hash | Set-Content "$file.sha256"
            Write-Host "Backup $server bytes=$((Get-Item $file).Length)"
        } else {
            if ((Get-FileHash $file).Hash -ne (Get-Content "$file.sha256")) {throw 'Backup mismatch'}
            $env:MYSQL_ROOT_PASSWORD=$env:MYSQL_PWD
            $copy=Invoke-Engine run --pull never -d --network none --label "hwjy.r1.restore=$($state.tag)" --name "hwjy-r1-restore-$server-$([guid]::NewGuid().ToString('N').Substring(0,8))" --memory 768m -e MYSQL_ROOT_PASSWORD $images[$server] --character-set-server=utf8mb4 --collation-server=utf8mb4_bin
            if ($copy -notmatch '^[a-f0-9]{64}$') {throw 'Missing restore id'}
            for($i=0;$i -lt 100;$i++) {
                $uuid=& docker --context desktop-linux exec -e MYSQL_PWD $copy mysql -uroot '--host=127.0.0.1' -BN -e 'SELECT @@server_uuid' 2>$null
                if (!$LASTEXITCODE -and $uuid -match '^[a-f0-9-]{36}$' -and $uuid -ne $state[$server].uuid) {break}
                Start-Sleep 1
            }
            if ($i -ge 100) {throw 'Restore server not ready'}
            $null=Invoke-Engine exec -e MYSQL_PWD $copy mysql -uroot -e "CREATE USER 'g1_def'@'%' ACCOUNT LOCK; GRANT SELECT,INSERT,UPDATE,EXECUTE ON $database.* TO 'g1_def'@'%';"
            $restore=Start-Process docker -WindowStyle Hidden -Wait -PassThru -ArgumentList @('--context','desktop-linux','exec','-i','-e','MYSQL_PWD',$copy,'mysql','-uroot','--default-character-set=utf8mb4') -RedirectStandardInput $file -RedirectStandardError "$file.restore.err"
            if ($restore.ExitCode) {throw 'Restore failed'}
            $actual=Invoke-Engine exec -e MYSQL_PWD $copy mysql -uroot -BN $database -e $summary
            if (($actual -join ',') -cne ((Get-Content "$file.count") -join ',')) {throw "Mismatch $server"}
            Write-Host "Restored $server independent=$uuid verified $($actual -join ' / ')"
            $null=Invoke-Engine stop --timeout 90 $copy
        }
    } finally { $env:MYSQL_PWD=$null; $env:MYSQL_ROOT_PASSWORD=$null }
}
