[CmdletBinding()]
param([switch]$Full)
$ErrorActionPreference='Stop'
if ((Get-Location).Path -ne (Split-Path $PSScriptRoot -Parent)) {throw 'Run from the G2 checkout root'}
Get-ChildItem Env: | Where-Object Name -match '^(ADMINCORE_|DbConfig__|ReliableMessaging__|ASPNETCORE_|DOTNET_ENVIRONMENT|G2_|HWJY_GATE_|MYSQL_PWD|COMPOSE_|TEST_PORT|TEST_SECRETS)' | ForEach-Object { [Environment]::SetEnvironmentVariable($_.Name,$null,'Process') }
$env:DOTNET_PROCESSOR_COUNT=3
$env:MSBUILDDISABLENODEREUSE='1'
. "$PSScriptRoot/g2-instance.ps1"
$proof=Start-G2Instance
$dir="artifacts/g2/$($proof.project)"
Write-Host "G2 project=$($proof.project) port=$($proof.port) evidence=$dir"
try {
    Initialize-G2Database $proof
    dotnet restore src/ZhonTai.sln --disable-parallel *> "$dir/restore.log"
    dotnet build src/ZhonTai.sln -c Release -m:1 -nodeReuse:false --no-restore --tl:off *> "$dir/build.log"
    dotnet build tools/Hwjy.G2 -c Release -m:1 -nodeReuse:false --tl:off *> "$dir/lab-build.log"
    $lab='tools/Hwjy.G2/bin/Release/net10.0/Hwjy.G2.dll'
    Assert-G2Instance $proof
    dotnet $lab migrate | Tee-Object "$dir/migration.log"
    $env:G2_MIGRATE=$null
    Assert-G2Instance $proof
    Read-Db $proof.id "USE hwjy_g2_test; CREATE TRIGGER g2_capture AFTER INSERT ON pub_outbox FOR EACH ROW INSERT INTO g2_test_observed VALUES(NEW.id, CONNECTION_ID());"
    Read-Db $proof.id @"
USE hwjy_g2_test;
CREATE TRIGGER g2_transitions AFTER UPDATE ON pub_outbox FOR EACH ROW
 INSERT INTO g2_test_transition VALUES(NEW.event_id,NEW.consumer_key,NEW.status,NEW.external_state,
 NEW.attempt_count,TIMESTAMPDIFF(MICROSECOND,NEW.updated_at,NEW.next_attempt_at),
 OLD.status='Processing' AND NEW.status='Processing' AND OLD.lease_until<NEW.lease_until,NEW.updated_at);
"@
    dotnet test src/modules/admin/ZhonTai.Admin.Tests -c Release --no-build --filter 'FullyQualifiedName~MessagingTests' --results-directory $dir '--logger:trx;LogFileName=unit.trx'
    Assert-G2Instance $proof
    dotnet $lab suite | Tee-Object "$dir/cases.log"
    Assert-G2Instance $proof
    $env:G2_PRIVATE=$env:TEST_SECRETS
    $probeLease=[Threading.Mutex]::new($false,'Local\HWJY-G2-Host-Probe')
    $held=$false
    try {
        try { $held=$probeLease.WaitOne(180000) } catch [Threading.AbandonedMutexException] { $held=$true }
        if (!$held) { throw 'Host probe is busy' }
        dotnet $lab host | Tee-Object "$dir/host.log"
    } finally {
        if ($held) { $probeLease.ReleaseMutex() }
        $probeLease.Dispose()
    }
    $env:G2_APP=$null
    $env:G2_MARKER=$null
    if ($Full) {
        Push-Location ui/zhontai.ui.admin.vue3
        try {pnpm.cmd install --frozen-lockfile *> "$root/$dir/install.log"} finally {Pop-Location}
        Assert-G2Instance $proof
        Set-TrialDatabases $proof
        dotnet test src/modules/admin/ZhonTai.Admin.Tests -c Release --no-build --list-tests --filter 'P0Gate=Required&P0Dependency=MySql' *> "$dir/mysql-selected.log"
        pwsh -NoProfile -File tools/run-quality-gate.ps1 -Mode Full -G2Managed -NoRestore *> "$dir/full.log"
        Get-Content "$dir/full.log" -Tail 2
        $trx=[regex]::Match((Get-Content "$dir/full.log" -Raw),'p0-Full-[0-9a-f]{32}\.trx').Value
        if (!$trx) {throw 'Missing Full Gate report'}
        Copy-Item -LiteralPath "artifacts/quality/$trx" -Destination "$dir/full.trx"
        foreach ($name in 'backend-build','backend-Full','frontend-lint','frontend-typecheck','frontend-test','frontend-build') {
            Copy-Item -LiteralPath "artifacts/quality/$name.log" -Destination $dir
        }
    }
} finally {
    Stop-G2Instance $proof | Tee-Object "$dir/cleanup.log"
}
