[CmdletBinding()]
param([ValidateSet('Full', 'Local')][string]$Mode = 'Local', [switch]$NoRestore,
    [ValidateSet('All', 'Frontend', 'Backend')][string]$Scope = 'All',
    [switch]$DockerMySql, [switch]$G2Managed, [switch]$G1OfflineReference,
    [string]$MySqlBinaryDirectory, [string]$MySqlWorkingDirectory,
    [ValidatePattern('^[0-9a-f]{40}$')][string]$BaselineSha, [switch]$Integration)
$ErrorActionPreference = 'Stop'
if ($G2Managed -and ($DockerMySql -or $G1OfflineReference -or $Mode -ne 'Full' -or $MySqlBinaryDirectory -or $MySqlWorkingDirectory)) {
    throw 'G2 requires a dedicated managed instance'
}
if ($DockerMySql -and ($MySqlBinaryDirectory -or $MySqlWorkingDirectory)) { throw 'Docker and Windows paths are mutually exclusive' }
if ($G1OfflineReference -and (!$DockerMySql -or $Mode -ne 'Full')) { throw 'G1 offline reference requires Docker Full' }
if ($DockerMySql -and $Mode -ne 'Full') { throw 'Docker requires Full mode' }
if ($Scope -eq 'Frontend' -and ($DockerMySql -or $G2Managed -or $MySqlBinaryDirectory -or $MySqlWorkingDirectory)) {
    throw 'Database parameters require a backend scope'
}
$root = Split-Path $PSScriptRoot -Parent
$results = Join-Path $root 'artifacts/quality'
New-Item -ItemType Directory -Force -Path $results | Out-Null
try {
    $checks = @('-B', "$PSScriptRoot/quality/engineering.py")
    if ($BaselineSha) { $checks += @('--base', $BaselineSha) }
    if ($Integration) { $checks += '--integration' }
    & python @checks
    if ($LASTEXITCODE) { throw 'Engineering checks failed.' }
    if ($Scope -ne 'Frontend' -or $Integration -or $BaselineSha) {
        $dbOptions = @()
        if ($Integration) { $dbOptions += '-Integration' }
        if ($BaselineSha) { $dbOptions += @('-BaselineSha', $BaselineSha) }
        & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'database.ps1') validate @dbOptions
        if ($LASTEXITCODE) { throw 'Database catalog rejected.' }
    }
    if ($Scope -ne 'Frontend') {
        & python -B (Join-Path $PSScriptRoot 'db/test_catalog.py')
        if ($LASTEXITCODE) { throw 'Database policy tests failed.' }
        $releaseBuild = @('build', (Join-Path $PSScriptRoot 'AdminCore.P0.Release'), '-c', 'Release', '--tl:off')
        if ($NoRestore) { $releaseBuild += '--no-restore' }
        & dotnet @releaseBuild
        if ($LASTEXITCODE) { throw 'Database release CLI build failed.' }
        & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'test-gate-report.ps1')
        if ($LASTEXITCODE -ne 0) { throw 'Gate report validation tests failed.' }
        $backend=@('-NoProfile','-File',(Join-Path $PSScriptRoot 'run-p0-gate.ps1'),'-Mode',$Mode)
        if ($G2Managed) { $backend+='-G2Managed' }
        if ($DockerMySql) { $backend+='-DockerMySql' }
        if ($G1OfflineReference) { $backend+='-G1OfflineReference' }
        if ($NoRestore) { $backend+='-NoRestore' }
        if ($MySqlBinaryDirectory) { $backend+=@('-MySqlBinaryDirectory',$MySqlBinaryDirectory) }
        if ($MySqlWorkingDirectory) { $backend+=@('-MySqlWorkingDirectory',$MySqlWorkingDirectory) }
        & pwsh @backend
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
    if ($Scope -ne 'Frontend') {
        & "$PSScriptRoot/Platform03/Check-Projects.ps1" -Results $results
    }
    if ($Scope -ne 'Backend') {
        Push-Location (Join-Path $root 'ui/zhontai.ui.admin.vue3')
        try {
            foreach ($check in @('lint', 'typecheck', 'test', 'build')) {
                & pnpm run $check 2>&1 | Tee-Object -FilePath (Join-Path $results "frontend-$check.log") | Out-Host
                if ($LASTEXITCODE -ne 0) { throw "Frontend $check failed." }
                if ($check -eq 'test') {
                    . "$PSScriptRoot/testing/suites.ps1"
                    $null=Get-NodeTotals (Get-Content (Join-Path $results 'frontend-test.log') -Raw)
                }
            }
        } finally { Pop-Location }
    }
    Write-Host "Quality $Mode ($Scope) Gate PASSED. Evidence: $results"
    exit 0
} catch {
    [Console]::Error.WriteLine('Quality Gate FAILED: ' + $_.Exception.Message)
    exit 1
}
