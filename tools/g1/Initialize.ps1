#requires -Version 7.2
param([switch]$Lab,[switch]$EnableLocalMock,[string]$Kit='D:\Code\G1-02_Mock_Kit_V1.0.zip')
if (@($env:ASPNETCORE_ENVIRONMENT,$env:DOTNET_ENVIRONMENT) | Where-Object { $_ -and $_ -ne 'Development' }) { throw 'Development only' }
if (!$EnableLocalMock) { throw 'Explicit -EnableLocalMock required' }
. "$PSScriptRoot/Local.ps1"
& "$PSScriptRoot/Verify-Kit.ps1" -Kit $Kit
Open-LocalStack -Create
Initialize-MockSource
. "$PSScriptRoot/Provision.ps1"
$environmentBefore=@{}
foreach ($key in 'ASPNETCORE_ENVIRONMENT','DOTNET_ENVIRONMENT','HWJY_G1_LOCAL','HWJY_G1_ROOT') {
    $environmentBefore[$key]=[Environment]::GetEnvironmentVariable($key,'Process')
}
try {
    Install-Local
} finally {
    foreach ($key in $environmentBefore.Keys) {
        $oldValue=$environmentBefore[$key]
        if ($null -eq $oldValue) { $oldValue=[NullString]::Value }
        [Environment]::SetEnvironmentVariable($key,$oldValue,'Process')
    }
}
