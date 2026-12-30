# A short-lived Lab permission change. Restore even on EOF, timeout or a browser assertion.
#requires -Version 7.2
if ($env:HWJY_G1_LOCAL -ne 'lab' -or $env:HWJY_G1_BROWSER -ne 'isolated-lab') { throw 'Browser Lab only' }
$Lab=$true
. "$PSScriptRoot/Local.ps1"
Open-LocalStack
$condition="Id=726122800000112 AND Code='api:admin:nanda:product-scope' AND IsDeleted=0"
if ($env:HWJY_G103 -eq 'isolated-v3') { $condition="Id=726122900000110 AND Code='api:admin:nanda:sandbox-scope' AND IsDeleted=0" }
function Get-LabScope {
    Invoke-LocalSql main "SELECT CAST(Enabled AS UNSIGNED) FROM hwjy_g1_main.base_permission WHERE $condition"
}
if ((Get-LabScope) -ne '1') { throw 'Unexpected state; no changes' }
try {
    Invoke-LocalSql main "UPDATE hwjy_g1_main.base_permission SET Enabled=0 WHERE $condition AND Enabled=1"
    if ((Get-LabScope) -ne '0') { throw 'Revocation failed' }
    [Console]::WriteLine('LAB_REVOKED')
    [Console]::Out.Flush()
    [void][Console]::In.ReadLineAsync().Wait(45000)
} finally {
    Invoke-LocalSql main "UPDATE hwjy_g1_main.base_permission SET Enabled=1 WHERE $condition AND Enabled=0"
    if ((Get-LabScope) -ne '1') { throw 'Restoration failed' }
    [Console]::WriteLine('LAB_RESTORED')
}
