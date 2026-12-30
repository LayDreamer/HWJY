#requires -Version 7.4
param([Parameter(Mandatory)][ValidateSet('Install','Start','Stop','Check','Rollback','Recover','Fixtures')][string]$Action)
. "$PSScriptRoot/common.ps1"
$state = "$root/.pub01"
$proofPath = "$state/identity.json"
$env:TEST_PORT='33307'
function Get-TrialLogRights($id) {
    # MySQL stores escaped underscores in database-level grants. Reject wildcard scopes and grants via other objects.
    $rights=@(Read-Db $id @'
SET @who=CONCAT(QUOTE('hwjy_log'),'@',QUOTE('%'));
SELECT PRIVILEGE_TYPE FROM information_schema.SCHEMA_PRIVILEGES
 WHERE GRANTEE=@who AND BINARY TABLE_SCHEMA=CONCAT('admincore',CHAR(92),'_host',CHAR(92),'_log') AND IS_GRANTABLE='NO'
UNION ALL SELECT 'unexpected' FROM information_schema.SCHEMA_PRIVILEGES
 WHERE GRANTEE=@who AND (BINARY TABLE_SCHEMA<>CONCAT('admincore',CHAR(92),'_host',CHAR(92),'_log') OR IS_GRANTABLE<>'NO')
UNION ALL SELECT 'unexpected' FROM information_schema.USER_PRIVILEGES WHERE GRANTEE=@who AND PRIVILEGE_TYPE<>'USAGE'
UNION ALL SELECT 'unexpected' FROM information_schema.TABLE_PRIVILEGES WHERE GRANTEE=@who
UNION ALL SELECT 'unexpected' FROM information_schema.COLUMN_PRIVILEGES WHERE GRANTEE=@who
UNION ALL SELECT 'unexpected' FROM mysql.role_edges WHERE TO_USER='hwjy_log' AND TO_HOST='%'
UNION ALL SELECT 'unexpected' FROM mysql.procs_priv WHERE User='hwjy_log' AND Host='%';
'@)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot verify trial log privileges.' }
    return ($rights | Sort-Object) -join ','
}
if ($Action -eq 'Install') {
    if ((Test-Path $state) -or ([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port |
        Where-Object { $_ -in 33307,19511,19512 })) { throw 'Fresh directory and free PUB-01 ports required.' }
    $project='hwjyt'+[guid]::NewGuid().ToString('N')
    $env:TEST_SECRETS="$state/$project"
    New-Item -ItemType Directory $env:TEST_SECRETS | Out-Null
    New-LocalKey $env:TEST_SECRETS mysql_root
    # Avoid prior trial networks. Docker remains authoritative for overlaps and concurrent installs.
    $used=docker network inspect @(docker network ls -q) --format '{{range .IPAM.Config}}{{println .Subnet}}{{end}}'
    $env:PUB01_SUBNET=1..254 | ForEach-Object {"10.213.$_.0/28"} | Where-Object {$_ -notin $used} | Get-Random
    if (!$env:PUB01_SUBNET) {throw 'No available trial subnet.'}
    $env:PUB01_SUBNET | Set-Content "$state/subnet"
    $env:DB_UUID='initializing'
    docker compose -p $project -f "$PSScriptRoot/isolated.yaml" -f "$PSScriptRoot/pub01.yaml" up -d --wait --wait-timeout 120 db
    $proof=Get-DbProof $project db 33307 "${project}_data"
    if ((Read-Db $proof.id 'show databases') -join ',' -ne 'information_schema,mysql,performance_schema,sys') {throw 'Expected empty trial instance.'}
    $proof | ConvertTo-Json | Set-Content $proofPath
    Initialize-Local $proof $env:TEST_SECRETS
    dotnet tools/Hwjy.Init/bin/Release/net10.0/Hwjy.Init.dll $proof.serverUuid $env:TEST_SECRETS 127.0.0.1 33307 --permissions
    # Only the dedicated migrator needs REFERENCES to declare the local composite foreign key.
    Read-Db $proof.id "GRANT REFERENCES ON ``admincore\_host``.* TO 'hwjy_migrate'@'%';"
    if ((Get-TrialLogRights $proof.id) -ceq 'DELETE,INSERT,SELECT') {
        Read-Db $proof.id "REVOKE DELETE ON ``admincore\_host\_log``.* FROM 'hwjy_log'@'%';"
    }
} else {
    $proof=Get-Content $proofPath -Raw | ConvertFrom-Json
    $project=$proof.project
    if ($project -cnotmatch '^hwjyt[a-f0-9]{32}$') {throw 'Invalid trial identity.'}
    $env:TEST_SECRETS="$state/$project"
    $env:PUB01_SUBNET=(Get-Content "$state/subnet" -Raw).Trim()
}
$current=Get-DbProof $project db 33307 "${project}_data"
foreach ($key in 'id','project','serverUuid','port','dataDirectory','network','volume','image') {
    if ($proof.$key -cne $current.$key) {throw 'Trial identity changed.'}
}
if ((docker inspect $current.id --format '{{index .Config.Labels "com.docker.compose.project.working_dir"}}') -ne $PSScriptRoot) {
    throw 'Trial installation directory changed.'
}
if ($Action -in 'Install','Start','Check','Recover','Fixtures' -and (Get-TrialLogRights $current.id) -cne 'INSERT,SELECT') {
    throw 'Unexpected trial log privileges.'
}
$env:DB_UUID=$proof.serverUuid
$dc=@('compose','-p',$project,'-f',"$PSScriptRoot/isolated.yaml",'-f',"$PSScriptRoot/pub01.yaml")
function Invoke-CatalogInit {
    dotnet tools/Hwjy.Init/bin/Release/net10.0/Hwjy.Init.dll $proof.serverUuid $env:TEST_SECRETS 127.0.0.1 33307 --pub01 @args
}
function Assert-CatalogStopped {
    # Include paused/restarting and one-off application containers, not just normal running services.
    $other = docker ps --all --filter "label=com.docker.compose.project=$project" --format '{{.ID}} {{.State}}'
    foreach ($line in $other) {
        $id,$status=$line.Split(' ')
        if (!$proof.id.StartsWith($id) -and $status -notin 'created','exited','dead') {
            throw 'Stop PUB-01 application containers before rollback.'
        }
    }
    if ((Read-Db $proof.id @'
select exists(select 1 from admincore_host.pub_catalog_item)
    or exists(select 1 from admincore_host.pub_catalog_audit)
    or exists(select 1 from admincore_host.base_role_permission
              where PermissionId=726122930100010 or PermissionId between 726122930100020 and 726122930100027);
'@) -ne '0') {throw 'Only an empty, unassigned trial may be rolled back. Retain populated volumes for recovery.'}
}
# Serialize Start/Stop/Fixtures with the complete rollback, including the brief account lock.
$operation=[IO.File]::Open("$env:TEST_SECRETS/installer.lock",'OpenOrCreate','ReadWrite','None')
try {
switch ($Action) {
    Install { Invoke-CatalogInit --permissions }
    Check { Invoke-CatalogInit --permissions }
    Start {
        docker @dc up -d --no-deps --wait --wait-timeout 110 api web
        docker @dc ps --format '{{.Service}} {{.Health}}'
    }
    Stop { docker @dc stop web api }
    Rollback {
        Assert-CatalogStopped
        if ((Read-Db $proof.id "select count(*) from mysql.user where User='hwjy_app' and Host='%' and account_locked='N'") -ne '1') {
            throw 'Unexpected writer account state. No account change made.'
        }
        # Locking a MySQL account prevents new connections but does not evict existing sessions.
        Read-Db $proof.id "ALTER USER 'hwjy_app'@'%' ACCOUNT LOCK"
        try {
            if ((Read-Db $proof.id @'
select @@performance_schema=1 and
       exists(select 1 from mysql.user where User='hwjy_app' and Host='%' and account_locked='Y') and
       not exists(select 1 from performance_schema.threads where PROCESSLIST_USER in ('hwjy_app','hwjy_migrate'));
'@) -ne '1') {throw 'PUB-01 writer or migration session still active.'}
            Assert-CatalogStopped
            # A process-scoped witness cannot become a stale permit in a restored installation directory.
            $created=$false
            $window=[Threading.EventWaitHandle]::new($true,'ManualReset',"Local\PUB01-rollback-$($proof.serverUuid)",[ref]$created)
            if (!$created) { $window.Dispose(); throw 'Existing PUB-01 rollback window.' }
            try { Invoke-CatalogInit --rollback } finally { $window.Dispose() }
        } finally {
            Read-Db $proof.id "ALTER USER 'hwjy_app'@'%' ACCOUNT UNLOCK"
        }
    }
    Recover { Invoke-CatalogInit --recover }
    Fixtures {
        if (docker @dc ps --status running -q api web) {throw 'Stop candidate applications before provisioning synthetic users.'}
        foreach ($name in 'pubalpha','pubbeta','pubview','pubnone') { New-LocalKey $env:TEST_SECRETS $name 12 }
        Invoke-CatalogInit --catalog-fixtures
    }
}
} finally { $operation.Dispose() }
