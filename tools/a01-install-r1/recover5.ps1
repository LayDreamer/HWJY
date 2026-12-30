#Requires -Version 7.4
# Source and target are two separately created T5 / T5R export labs. No user-supplied SQL or schema name.
$ErrorActionPreference='Stop'
$home5=(Get-Location).Path
$run5=(Resolve-Path "$home5/../..").Path
if ($home5 -ne (Get-Location).Path -or $home5 -ne "$run5\T5\Source" -or
    !($run5+'\').StartsWith('D:\Code\HWJY\I01\',[StringComparison]::OrdinalIgnoreCase)) {throw 'Exclusive split rehearsal only'}
$target5=(Resolve-Path "$run5/T5R/Source").Path
if ($target5 -ne "$run5\T5R\Source") {throw 'Unexpected destination'}
foreach ($folder in $home5,$target5) {
    if ((Get-Item $folder).Attributes -band [IO.FileAttributes]::ReparsePoint -or (Test-Path "$folder/.git")) {throw 'Redirected source'}
}
if ((Get-FileHash "$home5/database/i01-a05.json").Hash -ne (Get-FileHash "$target5/database/i01-a05.json").Hash) {throw 'Profile mismatch'}
function Invoke-A05Transfer([string]$Schema,[IO.MemoryStream]$Buffer,[switch]$Dump) {
    if ($Schema -cnotin 'admincore_host','admincore_host_log') {throw 'Unexpected schema'}
    if (!$Dump -and $source -ne $target5) {throw 'Write target is not the recovery lab'}
    Assert-A05Quiescent
    $info=[Diagnostics.ProcessStartInfo]::new('docker')
    $info.UseShellExecute=$false
    $info.CreateNoWindow=$true
    $info.RedirectStandardOutput=$true
    $info.RedirectStandardError=$true
    $info.RedirectStandardInput=$true
    $info.Environment['MYSQL_PWD']=$secrets.migrate
    $options=if ($Dump) {
        'mysqldump','--single-transaction','--no-tablespaces','--skip-triggers','--skip-comments','--skip-add-drop-table','--skip-add-locks','--skip-lock-tables','--hex-blob','--set-gtid-purged=OFF','--order-by-primary','--skip-disable-keys'
    } else { 'mysql','--binary-mode=1','--one-database' }
    $endpoint='--host=127.0.0.1','--protocol=tcp','--ssl-mode=REQUIRED','--user=a05_migrate','--default-character-set=utf8mb4',$Schema
    foreach ($arg in (@('--context','desktop-linux','exec','-i','-e','MYSQL_PWD',$a05.id)+$options+$endpoint)) { $info.ArgumentList.Add($arg) }
    $client=[Diagnostics.Process]::Start($info)
    try {
        $errors=$client.StandardError.ReadToEndAsync()
        if ($Dump) {
            $client.StandardInput.Close()
            $client.StandardOutput.BaseStream.CopyTo($Buffer)
        } else {
            $quiet=$client.StandardOutput.ReadToEndAsync()
            $Buffer.Position=0
            try { $Buffer.CopyTo($client.StandardInput.BaseStream) } finally { $client.StandardInput.Close() }
        }
        if (!$client.WaitForExit(90000) -or $client.ExitCode) {
            $code=[regex]::Match($errors.Result,'(?i)ERROR:? [0-9]+').Value
            throw "Transfer failed schema=$Schema dump=$Dump $code"
        }
    } finally { $client.Dispose() }
}
function Confirm-A05Reconstruction {
    $backups=@{}
    $match=@()
    try {
        foreach ($reconstructionFolder in $home5,$target5) {
            Set-Location -LiteralPath $reconstructionFolder
            . ./tools/a05lab/Database.ps1
            Assert-A05Quiescent
            if ($reconstructionFolder -eq $home5) {
                & ./tools/a05lab/Lab.ps1 Verify
                $original=$a05
                $proof=$evidence
                if ((Invoke-A05Sql 'SELECT COUNT(*) FROM mkt_st_history') -lt 1) {throw 'Require nonempty source'}
            } else {
                if ($original.uuid -eq $a05.uuid -or $original.tag -eq $a05.tag -or $original.dbPort -eq $a05.dbPort -or
                    $original.id -eq $a05.id -or $original.subnet -eq $a05.subnet) {throw 'Recovery target is not isolated'}
                if ((Invoke-A05Local "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema IN ('admincore_host','admincore_host_log')") -ne '0') {
                    throw 'Recovery target is not empty'
                }
                Write-A05Evidence 'PASS remote-independent destination, new UUID, network, volume, container, loopback port, empty schemas'
            }
            foreach ($schema in 'admincore_host','admincore_host_log') {
                if ($reconstructionFolder -eq $target5) {
                    $originalBackup=$backups[$schema]
                    Invoke-A05Transfer $schema $originalBackup.Bytes
                }
                $bytes=[IO.MemoryStream]::new()
                Invoke-A05Transfer $schema $bytes -Dump
                $bytes.Position=0
                $digest=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
                $tables=[int](Invoke-A05Local "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$schema'")
                if ($bytes.Length -lt 1000 -or $tables -ne $(if($schema -eq 'admincore_host'){40}else{4})) {throw 'Incomplete snapshot'}
                if ($reconstructionFolder -eq $home5) {
                    $backups[$schema]=@{Bytes=$bytes;Digest=$digest;Count=$tables}
                } else {
                    try {
                        if ($digest -ne $originalBackup.Digest -or $tables -ne $originalBackup.Count) {throw "Re-export mismatch $schema"}
                        $match+=@{schema=$schema;sha256=$digest;tables=$tables;length=$bytes.Length;reExportEqual=$true}
                        Write-A05Evidence "PASS $schema tables=$tables compatible byte-identical deterministic re-export"
                    } finally { $bytes.Dispose() }
                }
            }
            if ($reconstructionFolder -eq $target5) {
                Grant-A05Runtime
                & ./tools/a05lab/Lab.ps1 Verify
                Assert-A05Quiescent
                $match | ConvertTo-Json | Set-Content -Encoding utf8NoBOM "$proof/recovery.json"
            }
        }
    } finally {
        foreach($item in $backups.Values) { $item.Bytes.Dispose() }
        Set-Location -LiteralPath $home5
    }
}
Confirm-A05Reconstruction

