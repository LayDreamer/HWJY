#Requires -Version 7.4
[CmdletBinding()]
param([Parameter(Mandatory)][string]$MySqlBinaryDirectory,[Parameter(Mandatory)][string]$MySqlWorkingDirectory)
$ErrorActionPreference='Stop'
if ($PWD.Path -ne (Resolve-Path "$PSScriptRoot/../..").Path -or (Test-Path .git) -or (Test-Path $MySqlWorkingDirectory)) {throw 'Fresh isolated export and database required'}
if (33306 -in [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port) {throw 'Full gate is busy'}
if (Get-ChildItem Env: | Where-Object Name -Match '^(HWJY_|DbConfig__|P0SchemaGuard__|ReliableMessaging__|ASPNETCORE_|DOTNET_ENVIRONMENT|G2_|ADMINCORE_|MYSQL_PWD)') {throw 'Fresh test process required'}
$env:DOTNET_PROCESSOR_COUNT=4
$env:MSBUILDDISABLENODEREUSE='1'
$dir=New-Item -ItemType Directory "artifacts/int-$([guid]::NewGuid().ToString('N'))"
function Invoke-VerifiedStep([string]$name,[string[]]$command) {
    $program=$command[0]
    $start=Get-Date
    $params=$command[1..($command.Length-1)]
    & $program @params *> "$dir/$name.log"
    $ec=$LASTEXITCODE
    [ordered]@{name=$name;start=$start;end=Get-Date;cmd=$command;exit=$ec;sha256=(Get-FileHash "$dir/$name.log").Hash} | ConvertTo-Json -Compress | Add-Content "$dir/steps.jsonl"
    Write-Host "$name exit=$ec"
    if ($ec -ne 0) {throw "Step failed $name"}
}
Write-Host "evidence=$dir"
Invoke-VerifiedStep release @('dotnet','build','src/ZhonTai.sln','-c','Release','-m:2','-nr:false','--tl:off')
Invoke-VerifiedStep marketing @('dotnet','test','src/modules/company/HWJY.Marketing.Tests','-c','Release','--no-build','--no-restore','--logger:trx;LogFileName=marketing.trx','--results-directory',"$dir")
[xml]$report=Get-Content "$dir/marketing.trx" -Raw
$units=@($report.TestRun.Results.UnitTestResult)
if ($units.Count -lt 42 -or @($units | Where-Object outcome -ne 'Passed').Count -or @($units.testId | Sort-Object -Unique).Count -ne $units.Count) {throw 'Marketing tests incomplete'}
Invoke-VerifiedStep mysqlnames @('dotnet','test','src/modules/admin/ZhonTai.Admin.Tests','-c','Release','--no-build','--list-tests','--filter','P0Gate=Required&P0Dependency=MySql')
Push-Location ui/zhontai.ui.admin.vue3
try {Invoke-VerifiedStep install @('pnpm.cmd','install','--offline','--frozen-lockfile','--package-import-method=copy')} finally {Pop-Location}
Invoke-VerifiedStep full @('pwsh','-NoProfile','-File','tools/run-quality-gate.ps1','-Mode','Full','-NoRestore','-MySqlBinaryDirectory',$MySqlBinaryDirectory,'-MySqlWorkingDirectory',$MySqlWorkingDirectory)
Write-Host 'Verified Release, standalone Marketing and native Full gate'

