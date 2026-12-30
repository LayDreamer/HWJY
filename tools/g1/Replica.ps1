#requires -Version 7.2
# A one-time drill. Build a fresh, separate lab with HWJY_G1_R2_CLONE=isolated first.
param([switch]$EnableLocalMock,[ValidatePattern('^[a-f0-9]{12}$')][string]$DestinationTag)
$ErrorActionPreference='Stop'
if(!$EnableLocalMock -or !$DestinationTag -or $env:HWJY_G1_R2_CLONE -or $env:HWJY_FORMAL_PROFILE){throw 'Local drill only'}
. "$PSScriptRoot/Sandbox.ps1" -EnableLocalMock -Action Quiesce
if($state.tag -eq $DestinationTag){throw 'Identical stacks'}
$primary=$state
$label=[guid]::NewGuid().ToString('N')
& "$PSScriptRoot/Recovery.ps1" Backup $label
$pair="$homeDir/backup-$label"
$env:HWJY_G1_R2_CLONE='isolated'
. "$PSScriptRoot/Sandbox.ps1" -EnableLocalMock -Action Quiesce
if(!$clone -or $state.tag -cne $DestinationTag -or $ports.main -ne 35513 -or $ports.ods -ne 35512 -or
    (Invoke-LocalSql main 'SELECT COUNT(*) FROM hwjy_g1_main.int_nd_task') -ne 0 -or
    (Invoke-LocalSql main 'SELECT COUNT(*) FROM hwjy_g1_main.mdm_nd_link') -ne 0 -or
    [int](Invoke-LocalSql main 'SELECT COUNT(*) FROM hwjy_g1_main.std_projection_applied') -gt 25){throw 'Not the fresh drill destination'}
foreach($server in 'source','ods','main'){
    Confirm-LocalServer $server
    if($state[$server].uuid -eq $primary[$server].uuid -or $state[$server].volume -eq $primary[$server].volume){throw 'Shared identity'}
}
foreach($server in 'main','ods'){
    $file="$pair/$server.sql"
    if((Get-FileHash $file).Hash -cne (Get-Content "$file.sha256")){throw 'Damaged pair'}
}
foreach($server in 'main','ods'){
    $file="$pair/$server.sql"
    $env:MYSQL_PWD=Read-Secret "$server-root"
    try {
        $restore=Start-Process docker -WindowStyle Hidden -Wait -PassThru -ArgumentList @('--context','desktop-linux','exec','-i','-e','MYSQL_PWD',$state[$server].id,'mysql','-uroot','--default-character-set=utf8mb4') -RedirectStandardInput $file -RedirectStandardError "$file.replica.err"
        if($restore.ExitCode){throw "Restore failed $server"}
    } finally {$env:MYSQL_PWD=$null}
    Write-Host "Replica restored $server sha256=$((Get-FileHash $file).Hash)"
}
# Recreating routines drops their EXECUTE grants. Restore only known lab roles.
$grant="GRANT EXECUTE ON PROCEDURE hwjy_g1_capture.sp_nd_schedule TO 'g1_center'@'%';"
foreach($a in @('product','activity','synthetic')+@($profiles.alias)){
    foreach($proc in 'claim','stage','renew','publish','fail'){
        $grant+="GRANT EXECUTE ON PROCEDURE hwjy_g1_capture.sp_nd_$proc TO 'g1_${a}_agent'@'%';"
    }
}
Invoke-LocalSql ods $grant
Write-Host "Restored procedure grants on verified replica"
. "$PSScriptRoot/Sandbox.ps1" -EnableLocalMock -Action Verify
foreach($server in 'source','ods','main'){
    Confirm-LocalServer $server
    $null=Invoke-Engine stop $state[$server].id
    try {
        $test=if($server -eq 'source'){'preflight'}else{'tick'}
        $null=& dotnet tools/Hwjy.G1/bin/R1/Release/net10.0/Hwjy.G1.dll $test 2>$null
        if(!$LASTEXITCODE){throw 'Disconnected DB accepted'}
        Write-Host "Outage $server rejected"
    } finally {
        Open-LocalStack -Resume
    }
    Invoke-G1 @($test)
    Write-Host "Reconnected $server PASS"
}
try {
    . "$PSScriptRoot/Sandbox.ps1" -EnableLocalMock -Action Start
    Invoke-G1 @('health')
    foreach($url in 'http://127.0.0.1:18512/health/ready','http://127.0.0.1:18511/'){
        if((Invoke-WebRequest -NoProxy $url).StatusCode -ne 200){throw 'Unavailable'}
    }
    $round=Invoke-LocalSql ods "SELECT MIN(round_id) FROM int_run WHERE state='Published' AND source_object_id=401" g1_ods_query hwjy_g1_capture
    Invoke-G1 @('restore','master',$round)
    Write-Host 'Replica API Web Worker and frozen read PASS'
} finally { . "$PSScriptRoot/Sandbox.ps1" -EnableLocalMock -Action Quiesce }
