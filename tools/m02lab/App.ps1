# Sourced after checking both Docker and MySQL identity.
function Invoke-M02Runner([string]$Operation) {
    $bin="$lab/build/bin/M02Lab/release/M02Lab.dll"
    if (!(Test-Path $bin) -or (Get-ChildItem $PSScriptRoot -File -Include '*.cs','*.csproj' -Recurse |
        Where-Object LastWriteTimeUtc -gt (Get-Item $bin).LastWriteTimeUtc)) {
        & dotnet build tools/m02lab/M02Lab.csproj -c Release --artifacts-path "$lab/build" --tl:off -nodeReuse:false -p:NuGetAudit=false --source "$env:USERPROFILE/.nuget/packages" *> "$lab/build.log"
        if ($LASTEXITCODE) {throw 'Build M02Lab failed. Check the local dependency cache.'}
    }
    $lines=& dotnet $bin $Operation
    if ($LASTEXITCODE) {throw "M02Lab failed at $Operation"}
    $lines | ForEach-Object {
        $_
        Add-Content -LiteralPath "$lab/validation.txt" -Value "$([datetime]::UtcNow.ToString('s'))Z $_"
    }
}
function Grant-M02Runtime {
    $platform=Invoke-M02Sql "SELECT table_name FROM information_schema.tables WHERE table_schema='hwjy_m02_main' AND table_name REGEXP '^(base_|pub_g0_|fs_)';"
    # Read only the migration history needed by the strict startup check.
    $sql="GRANT SELECT ON hwjy_m02_main.p0_schema_migration TO 'm02_app'@'%';"
    foreach ($table in $platform) {
        if ($table -cnotmatch '^[A-Za-z0-9_]+$') {throw 'Unexpected table'}
        $sql+="GRANT SELECT ON hwjy_m02_main.$table TO 'm02_app'@'%';"
    }
    $sql+="GRANT UPDATE(LastLoginTime,LastLoginIP,LastLoginCountry,LastLoginProvince,LastLoginCity,ModifiedTime,ModifiedUserId,ModifiedUserName,ModifiedUserRealName) ON hwjy_m02_main.base_user TO 'm02_app'@'%';"
    foreach ($table in 'head','revision','grant','receipt','access') {
        $rights=if ($table -in 'head','grant') {'SELECT,INSERT,UPDATE'} else {'SELECT,INSERT'}
        $sql+="GRANT $rights ON hwjy_m02_main.mkt_cd_$table TO 'm02_app'@'%';"
    }
    if (!(Test-Path "$lab/m02_probe.key")) {[IO.File]::WriteAllText("$lab/m02_probe.key",[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24)))}
    $sql+="CREATE USER IF NOT EXISTS 'm02_probe'@'%' IDENTIFIED BY '$(Read-M02Key m02_probe)' REQUIRE SSL;"
    foreach ($table in 'head','revision','grant','receipt','access') {
        $sql+="GRANT SELECT ON hwjy_m02_main.mkt_cd_$table TO 'm02_probe'@'%';"
    }
    Invoke-M02Sql $sql
    $grants=Invoke-M02Sql "SELECT GROUP_CONCAT(CONCAT(table_name,':',perms) ORDER BY table_name) FROM (SELECT table_name, GROUP_CONCAT(privilege_type ORDER BY privilege_type SEPARATOR '/') AS perms FROM information_schema.table_privileges WHERE table_schema='hwjy_m02_main' AND table_name REGEXP '^mkt_cd_' AND grantee=CONCAT(QUOTE('m02_app'),'@',QUOTE('%')) GROUP BY table_name) t"
    if ($grants -ne 'mkt_cd_access:INSERT/SELECT,mkt_cd_grant:INSERT/SELECT/UPDATE,mkt_cd_head:INSERT/SELECT/UPDATE,mkt_cd_receipt:INSERT/SELECT,mkt_cd_revision:INSERT/SELECT') {throw 'Invalid M02 DML grants'}
    Write-Host $grants
}
function Confirm-M02Idle {
    if (Test-Path "$lab/api.pid.json") {
        $meta=Get-Content "$lab/api.pid.json" -Raw | ConvertFrom-Json
        if (Get-Process -Id $meta.pid -ErrorAction SilentlyContinue) {throw 'Stop the dedicated API first'}
    }
    $connections=Invoke-M02Sql "SELECT COUNT(*) FROM information_schema.processlist WHERE id<>CONNECTION_ID() AND USER NOT IN ('event_scheduler','system user')"
    if ($connections -ne '0') {throw 'Database connections remain'}
    Write-Host 'Verified application and database client connections=0'
}
function Invoke-M02Action([string]$Operation) {
    $env:ASPNETCORE_ENVIRONMENT='Development'
    $env:DOTNET_ENVIRONMENT='Development'
    $env:HWJY_M02_LAB='b72f91'
    $env:HWJY_M02_UUID=$state.uuid
    $env:HWJY_I01='A06'
    switch ($Operation) {
        'Init' {
            Confirm-M02Idle
            Invoke-M02Runner Init
            Invoke-M02Runner Migrate
            Grant-M02Runtime
        }
        'Migrate' {
            Confirm-M02Idle
            Invoke-M02Runner Migrate
            Grant-M02Runtime
        }
        'Guard' {Invoke-M02Runner Guard}
        'Probe' {
            . "$PSScriptRoot/Host.ps1"
            $null=Confirm-M02Api
            . "$PSScriptRoot/Probe.ps1"
            Test-M02Probe
        }
        'Reconcile' {
            Invoke-M02Runner Report
            $sql=Get-Content "$PSScriptRoot/Reconcile.sql" -Raw -Encoding utf8
            $rows=Invoke-M02Sql $sql
            $rows | Tee-Object -FilePath "$lab/reconciliation.txt"
            if ($rows -notcontains 'integrity_violations=0') {throw 'M02 audit reconciliation failed'}
        }
        'Report' {
            Invoke-M02Runner Report
            Invoke-M02Sql "SELECT CONCAT('logins=', COUNT(*)) FROM hwjy_m02_log.base_login_log; SELECT CONCAT('operations=',COUNT(*),', payloads=',COUNT(Params)+COUNT(Result)) FROM hwjy_m02_log.base_operation_log WHERE ApiPath LIKE '%campaign-design/%';"
        }
        'Pause' {
            if (Test-Path "$lab/web.pid.json") {
                $web=Get-Content "$lab/web.pid.json" -Raw | ConvertFrom-Json
                if (Get-Process -Id $web.pid -ErrorAction SilentlyContinue) {throw 'Stop the dedicated web server first'}
            }
            Confirm-M02Idle
            $null=Invoke-M02Docker stop --time 45 $state.id
            $stopped=(Invoke-M02Docker inspect --type container $state.id|ConvertFrom-Json)[0]
            if ($stopped.Id -cne $state.id -or $stopped.Config.Labels.'hwjy.m02' -cne $state.tag -or
                $stopped.State.Status -cne 'exited' -or $stopped.State.Running -or $stopped.State.OOMKilled -or
                $null -eq $stopped.State.ExitCode -or $stopped.State.ExitCode -ne 0) {throw 'Unconfirmed or abnormal MySQL exit'}
            Write-Host 'MySQL stopped (exit 0, no OOM), isolated network and volume retained'
        }
        default {. "$PSScriptRoot/Host.ps1"; Invoke-M02Host $Operation}
    }
}
