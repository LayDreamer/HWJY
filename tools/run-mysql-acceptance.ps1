[CmdletBinding()]
param([switch]$DockerMySql, [switch]$NoRestore, [string]$MySqlBinaryDirectory, [string]$MySqlWorkingDirectory, [switch]$G1OfflineReference)
$ErrorActionPreference = 'Stop'
if ($G1OfflineReference -and (!$DockerMySql)) { throw 'G1 offline reference requires Docker Full' }
$root = Split-Path $PSScriptRoot -Parent
$variables = @('ADMINCORE_HOST_MYSQL','ADMINCORE_HOST_MYSQL_LOG','ADMINCORE_T4_MYSQL','ADMINCORE_ACCEPTANCE_MYSQL',
    'ADMINCORE_ACCEPTANCE_SERVER_UUID','ADMINCORE_ACCEPTANCE_DATA_DIRECTORY','ADMINCORE_ACCEPTANCE_INSTANCE_STATE',
    'ADMINCORE_CONFIGCENTER_PATH','DbConfig__ConnectionString','DbConfig__Dbs__0__ConnectionString','MYSQL_PWD',
    'TEST_PORT','TEST_SECRETS','ASPNETCORE_ENVIRONMENT','DOTNET_ENVIRONMENT')
$original = @{}
foreach ($name in $variables) {
    $original[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
    [Environment]::SetEnvironmentVariable($name,[NullString]::Value,'Process')
}
$result = 1
$trial = $null
$control = @{}
$statePath = $null
try {
    $start = @{Action='Start'}
    if ($MySqlBinaryDirectory) { $start.BinaryDirectory=$MySqlBinaryDirectory }
    if ($MySqlWorkingDirectory) { $start.WorkingDirectory=$MySqlWorkingDirectory }
    if ($DockerMySql) {
        if ($MySqlBinaryDirectory -or $MySqlWorkingDirectory) { throw 'Docker requires fresh owned storage.' }
        . "$PSScriptRoot/docker-mysql.ps1"
        $trial = Start-Trial 33306 -OfflineReference:$G1OfflineReference
        $null=Assert-TrialProof $trial -OfflineReference:$G1OfflineReference
        Set-TrialDatabases $trial
    } else { & (Join-Path $PSScriptRoot 'ci-mysql.ps1') @start -Control $control }
    $statePath = $env:ADMINCORE_ACCEPTANCE_INSTANCE_STATE
    if (!$statePath) { throw 'Managed instance proof was not created.' }
    & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'run-p0-gate.ps1') -Mode Full -ManagedMySql -NoRestore:$NoRestore
    $result=$LASTEXITCODE
} catch {
    [Console]::Error.WriteLine('Isolated acceptance failed: '+$_.Exception.Message)
    $result=1
} finally {
    try {
        if ($trial) { Stop-Trial $trial -OfflineReference:$G1OfflineReference }
        elseif (!$DockerMySql -and $statePath) { & (Join-Path $PSScriptRoot 'ci-mysql.ps1') -Control $control -Action Stop -WorkingDirectory (Split-Path $statePath -Parent) }
    } catch { [Console]::Error.WriteLine('Owned acceptance instance cleanup failed: '+$_.Exception.Message); $result=1 }
    foreach ($name in $variables) {
        if ($null -eq $original[$name]) { [Environment]::SetEnvironmentVariable($name,[NullString]::Value,'Process') }
        else { [Environment]::SetEnvironmentVariable($name,$original[$name],'Process') }
    }
}
exit $result
