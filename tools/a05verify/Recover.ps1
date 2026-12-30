#Requires -Version 7.4
# Source and target are two separately created T5 / T5R export labs. No user-supplied SQL or schema name.
param([switch]$VerifyApplication)
$ErrorActionPreference='Stop'
$home5=(Resolve-Path "$PSScriptRoot/../..").Path
$run5=(Resolve-Path "$home5/../..").Path
if ($home5 -ne (Get-Location).Path -or $home5 -ne "$run5\T5\Source" -or
    !($run5+'\').StartsWith('D:\Code\HWJY\I01\',[StringComparison]::OrdinalIgnoreCase) -and
    $run5 -notmatch '^D:\\Code\\HWJY\\Temp\\A01-INT-02\\[A-Za-z0-9_-]+(?:\\[A-Za-z0-9_-]+)?$') {throw 'Exclusive split rehearsal only'}
$target5=(Resolve-Path "$run5/T5R/Source").Path
if ($target5 -ne "$run5\T5R\Source") {throw 'Unexpected destination'}
foreach ($folder in $home5,$target5) {
    for ($parent=Get-Item -LiteralPath $folder; $parent; $parent=$parent.Parent) {
        if ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint -or
            (Test-Path -LiteralPath (Join-Path $parent.FullName '.git'))) {throw 'Redirected source or worktree'}
    }
    if (!(Test-Path -LiteralPath "$folder/../Lab/instance.json" -PathType Leaf)) {throw 'Initialize the dedicated labs first'}
}
foreach ($relative in 'database/i01-a05.json','database/mysql/dev-log.json','tools/a05lab/Common.ps1','tools/a05lab/Database.ps1',
        'tools/a05lab/Lab.ps1','tools/a05lab/Client.ps1','tools/a05lab/Serve.ps1','tools/a05verify/Recover.ps1') {
    if ((Get-FileHash "$home5/$relative").Hash -ne (Get-FileHash "$target5/$relative").Hash) {throw "Profile mismatch $relative"}
}
function Invoke-A05Transfer([string]$Schema,[IO.MemoryStream]$Buffer,[switch]$Dump,[switch]$BusinessRows) {
    if ($Schema -cnotin 'admincore_host','admincore_host_log') {throw 'Unexpected schema'}
    if ($BusinessRows -and (!$Dump -or $Schema -cne 'admincore_host')) {throw 'Business row verification is read-only'}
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
    if ($BusinessRows) {
        $options+='--no-create-info'
        $endpoint+='mkt_st_task','mkt_st_history','mkt_st_source','mkt_st_item','mkt_st_receipt'
    }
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
function Get-A05BusinessDigest {
    $stream=[IO.MemoryStream]::new()
    try {
        Invoke-A05Transfer admincore_host $stream -Dump -BusinessRows
        if (!$stream.Length) { throw 'Missing business rows' }
        $stream.Position=0
        return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream))
    } finally { $stream.Dispose() }
}
function Test-A05RestoredApplication([string]$RegionCredential,[string]$ExpectedDigest) {
    if ($source -ne $target5 -or (Get-Location).Path -ne $target5) { throw 'Unexpected recovery Host' }
    . ./tools/a05lab/Client.ps1
    $restored=@()
    try {
        & ./tools/a05lab/Lab.ps1 Start -ApiOnly
        # The imported base_user hashes belong to the source sample. Use its regional
        # test identity only in memory. The target retains independent DB and JWT secrets.
        $accounts=@{region=$RegionCredential}
        $headers=@{Authorization=Connect-A05 region}
        $options=@{Headers=$headers;NoProxy=$true;TimeoutSec=15;MaximumRedirection=0;SkipHttpErrorCheck=$true}
        $scope=Invoke-RestMethod "$api/api/admin/stocktake/scope" @options
        if (!$scope.success -or $scope.data.duty -cne 'region' -or $scope.data.orgId -cne '850802000000000001') {
            throw 'Recovery account scope mismatch'
        }
        $body=@{expectedOrgId=$scope.data.orgId;keyword='2026-10';page=1;size=100} | ConvertTo-Json
        $page=Invoke-RestMethod "$api/api/admin/stocktake/page" -Body $body -Method Post -ContentType application/json @options
        if (!$page.success) { throw 'Restored stocktake list unavailable' }
        foreach ($batch in 'OLD-01','NEW-01') {
            $rows=@($page.data.items | Where-Object {
                $_.plan.category -ceq 'channel1' -and $_.plan.warehouse -ceq 'W01' -and
                $_.plan.cycle -ceq 'first' -and $_.plan.batchId -ceq $batch
            })
            if ($rows.Count -ne 1) { throw "Missing or duplicate recovery task $batch" }
            $body=@{expectedOrgId=$scope.data.orgId;id=$rows[0].id} | ConvertTo-Json
            $detail=Invoke-RestMethod "$api/api/admin/stocktake/detail" -Body $body -Method Post -ContentType application/json @options
            $task=$detail.data.task
            $history=$detail.data.history
            $coded=if ($batch -ceq 'OLD-01') {12} else {24}
            $line=if ($batch -ceq 'OLD-01') {'LINE-61'} else {'LINE-62'}
            if (!$detail.success -or $task.id -ne $rows[0].id -or $task.plan.batchId -cne $batch -or
                $task.plan.productCode -isnot [string] -or $task.plan.productCode -cne '00017' -or
                $task.snapshot.sourceKey -cne $line -or $task.snapshot.mappingVersion -cne '101' -or
                $task.version -ne 5 -or $task.approved -ne 100 -or $task.comparison.afterCutoff -ne 99 -or
                !$task.comparison.eligible -or ($history.action -join '/') -cne 'create/report/finance/approve/precheck' -or
                ($history.version -join '/') -cne '1/2/3/4/5' -or $history[1].count.coded -ne $coded -or
                $task.count.coded -ne $coded -or $task.count.batch -ne 100-$coded) { throw "Restored history changed $batch" }
            $restored+=[ordered]@{batch=$batch;productCode=$task.plan.productCode;sourceRow=$line;mapping=$task.snapshot.mappingVersion;
                history=$history.Count;coded=$coded;approved=$task.approved;afterCutoff=$task.comparison.afterCutoff}
        }
    } finally { & ./tools/a05lab/Lab.ps1 Stop -ApiOnly }
    # Host login changes the login log and profile. Verify all five stocktake tables separately.
    $actual=Get-A05BusinessDigest
    if ($actual -cne $ExpectedDigest) {throw 'Recovery Host changed business rows'}
    [ordered]@{login=$true;tasks=$restored;businessRowsSha256=$actual;sourceEqual=$true} |
        ConvertTo-Json -Depth 4 | Set-Content -Encoding utf8NoBOM "$proof/recovery-host.json"
    Write-A05Evidence 'PASS recovery Host login, two batches, five versions per batch, unchanged stocktake rows'
}
function Confirm-A05Reconstruction {
    $backups=@{}
    $match=@()
    try {
        foreach ($reconstructionPath in $home5,$target5) {
            Set-Location -LiteralPath $reconstructionPath
            . ./tools/a05lab/Database.ps1
            if ($source -ne $reconstructionPath -or $a05.source -ne $reconstructionPath -or
                (Get-Location).Path -ne $reconstructionPath) { throw 'Lab path changed' }
            Assert-A05Quiescent
            if ($reconstructionPath -eq $home5) {
                & ./tools/a05lab/Lab.ps1 Verify
                $original=$a05
                $proof=$evidence
                if ((Invoke-A05Sql 'SELECT COUNT(*) FROM mkt_st_history') -lt 1) {throw 'Require nonempty source'}
                if ($VerifyApplication) {
                    $regionCredential=$accounts.region
                    $businessDigest=Get-A05BusinessDigest
                }
            } else {
                if ($original.uuid -eq $a05.uuid -or $original.tag -eq $a05.tag -or $original.dbPort -eq $a05.dbPort -or
                    $original.id -eq $a05.id -or $original.subnet -eq $a05.subnet) {throw 'Recovery target is not isolated'}
                if ((Invoke-A05Local "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema IN ('admincore_host','admincore_host_log')") -ne '0') {
                    throw 'Recovery target is not empty'
                }
                Write-A05Evidence 'PASS remote-independent destination, new UUID, network, volume, container, loopback port, empty schemas'
            }
            foreach ($schema in 'admincore_host','admincore_host_log') {
                if ($reconstructionPath -eq $target5) {
                    $originalBackup=$backups[$schema]
                    Invoke-A05Transfer $schema $originalBackup.Bytes
                }
                $bytes=[IO.MemoryStream]::new()
                Invoke-A05Transfer $schema $bytes -Dump
                $bytes.Position=0
                $digest=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
                $tables=[int](Invoke-A05Local "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$schema'")
                if ($bytes.Length -lt 1000 -or $tables -ne $(if($schema -eq 'admincore_host'){40}else{4})) {throw 'Incomplete snapshot'}
                if ($reconstructionPath -eq $home5) {
                    $backups[$schema]=@{Bytes=$bytes;Digest=$digest;Count=$tables}
                } else {
                    try {
                        if ($digest -ne $originalBackup.Digest -or $tables -ne $originalBackup.Count) {throw "Re-export mismatch $schema"}
                        $match+=@{schema=$schema;sha256=$digest;tables=$tables;length=$bytes.Length;reExportEqual=$true}
                        Write-A05Evidence "PASS $schema tables=$tables compatible byte-identical deterministic re-export"
                    } finally { $bytes.Dispose() }
                }
            }
            if ($reconstructionPath -eq $target5) {
                Grant-A05Runtime
                & ./tools/a05lab/Lab.ps1 Verify
                Assert-A05Quiescent
                $match | ConvertTo-Json | Set-Content -Encoding utf8NoBOM "$proof/recovery.json"
                if ($VerifyApplication) { Test-A05RestoredApplication $regionCredential $businessDigest }
            }
        }
    } finally {
        foreach($item in $backups.Values) { $item.Bytes.Dispose() }
        Set-Location -LiteralPath $home5
    }
}
Confirm-A05Reconstruction
