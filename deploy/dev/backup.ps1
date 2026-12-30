function Save-LocalDatabase {
    if ($PSVersionTable.PSVersion -lt [version]'7.4') { throw '需要 PowerShell 7.4+' }
    $dev=Get-DevProof
    $path="$runtime/.secrets/backup-$([guid]::NewGuid().ToString('N')).sql"
    docker exec $dev.id bash -c (Get-Content "$PSScriptRoot/backup.sh" -Raw) > $path
    if ((Get-Item $path).Length -lt 1024) { throw '备份不完整' }
    $hash=(Get-FileHash $path).Hash
    $hash | Set-Content "$path.sha256"
    Write-Host "受控备份 $([IO.Path]::GetFileName($path)) SHA256 $hash"
}
function Test-LocalRestore([string]$name) {
    if ($name -notmatch '^backup-[a-f0-9]{32}\.sql$') {throw '请指定本项目备份文件名'}
    $path="$runtime/.secrets/$name"
    if ((Get-FileHash $path).Hash -ne (Get-Content "$path.sha256")) {throw '备份校验失败'}
    $test=Start-Trial 33307
    try {
        Read-Db $test.id "CREATE DATABASE admincore_host; CREATE DATABASE admincore_host_log;"
        $sql=[IO.File]::ReadAllText($path)
        if ($sql -match '(?im)^\s*(DROP|TRUNCATE|CREATE DATABASE)\b') {throw '拒绝破坏性脚本'}
        try {Read-Db $test.id $sql 2>$null} catch {throw '还原执行失败'}
        foreach($schema in 'admincore_host','admincore_host_log') {
            $stat="SELECT concat(table_name,':',table_collation) FROM information_schema.tables WHERE table_schema='$schema' ORDER BY table_name; SELECT Version,Checksum,Status FROM $schema.p0_schema_migration ORDER BY Version;"
            $expected=Read-Db (Get-DevProof).id $stat
            if (Compare-Object $expected (Read-Db $test.id $stat)) {throw '迁移版本或表不匹配'}
            Write-Host "$schema restored and verified"
        }
        if ((Read-Db $test.id "SELECT count(*) FROM admincore_host.base_user WHERE UserName='admin' AND PasswordEncryptType=1") -ne 1) {throw '账号恢复失败'}
    } finally {Stop-Trial $test}
}
