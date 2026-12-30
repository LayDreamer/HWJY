#requires -Version 7.5
# Restore both A06 databases to an empty, separately owned instance. Keep SQL only in memory.
[CmdletBinding()]
param([Parameter(Mandatory)][switch]$EnableLocal)
$ErrorActionPreference='Stop'
if(!$EnableLocal -or $env:DOCKER_HOST -or $PSScriptRoot -notmatch '^D:\\Code\\HWJY\\Temp\\A01-INT-02\\[A-Za-z0-9]{1,8}\\Run[A-Za-z0-9_-]{1,12}$' -or
   $PWD.Path -ne "$PSScriptRoot\T6\Source" -or (Test-Path "$PSScriptRoot/H6/Lab")){
    throw 'Require fresh H6 and a stopped T6 acceptance run'
}
$events=Get-Content ../Checks/accept-*/steps.jsonl | ConvertFrom-Json
if($events[-1].step -notlike '*-Pause' -or $events[-1].exit -ne 0){throw 'T6 was not stopped by acceptance'}
foreach($label in 'T6','H6'){
    for($dir="$PSScriptRoot\$label\Source";$dir;$dir=[IO.Path]::GetDirectoryName($dir)){
        if(([IO.File]::GetAttributes($dir) -band [IO.FileAttributes]::ReparsePoint) -or
            (Test-Path -LiteralPath "$dir/.git")){throw 'Unexpected local path'}
    }
}

function Invoke-TrialStream([ValidateSet('hwjy_m02_main','hwjy_m02_log')][string]$Schema,
                            [IO.MemoryStream]$Buffer,[switch]$Restore){
    Confirm-M02Idle
    if(!$script:verified -or ($Restore -and ($PWD.Path -ne "$PSScriptRoot\H6\Source" -or
        $state.id -ne $targetId -or $state.id -eq $original.id))){throw 'Unverified stream target'}
    $options=if($Restore){'mysql','--binary-mode=1','--one-database'}else{
        'mysqldump','--single-transaction','--no-tablespaces','--skip-triggers','--skip-comments',
        '--skip-add-drop-table','--skip-add-locks','--skip-lock-tables','--hex-blob',
        '--set-gtid-purged=OFF','--order-by-primary','--skip-disable-keys'
    }
    $info=[Diagnostics.ProcessStartInfo]::new('docker')
    $info.UseShellExecute=$false
    $info.CreateNoWindow=$true
    $info.RedirectStandardInput=$true
    $info.RedirectStandardOutput=$true
    $info.RedirectStandardError=$true
    $info.Environment['MYSQL_PWD']=Read-M02Key m02_migrate
    foreach($arg in (@('--context','desktop-linux','exec','-i','-e','MYSQL_PWD',$state.id)+$options+
        @('--host=127.0.0.1','--protocol=tcp','--ssl-mode=REQUIRED','--user=m02_migrate','--default-character-set=utf8mb4',$Schema))){
        $info.ArgumentList.Add($arg)
    }
    $process=[Diagnostics.Process]::Start($info)
    try {
        $errors=$process.StandardError.ReadToEndAsync()
        if($Restore){
            $null=$process.StandardOutput.ReadToEndAsync()
            $Buffer.Position=0
            try {$Buffer.CopyTo($process.StandardInput.BaseStream)}finally{$process.StandardInput.Close()}
        }else{
            $process.StandardInput.Close()
            $process.StandardOutput.BaseStream.CopyTo($Buffer)
        }
        if(!$process.WaitForExit(90000) -or $process.ExitCode){throw "MySQL stream rejected $Schema"}
    }finally{$process.Dispose()}
}

function Get-ContentDigest([string]$Text) {
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Text)))
}
function Get-TrialProof([string]$Schema,[IO.MemoryStream]$Buffer){
    $text=[Text.UTF8Encoding]::new($false,$true).GetString($Buffer.ToArray())
    $rows=@([regex]::Matches($text,'(?m)^INSERT INTO [^\n]+') | ForEach-Object Value)
    if(!$rows.Count -or $text -notmatch '(?m)^CREATE TABLE ' -or $text -match '(?mi)^(USE |DROP |CREATE DATABASE )'){
        throw 'Unexpected empty or destructive SQL stream'
    }
    # MySQL can emit the inherited utf8mb4 character set explicitly after restore.
    # Only normalize the two known column declarations; never alter the stream or DML.
    $ddl=$text -creplace '(?m)^(  \x60(?:Result|Operation)\x60 varchar\(16\)) CHARACTER SET utf8mb4( COLLATE utf8mb4_0900_bin NOT NULL,)$','$1$2'
    $sig=foreach($query in @(
        "SELECT table_name,engine,table_collation,create_options FROM information_schema.tables WHERE table_schema='$Schema' ORDER BY table_name",
        "SELECT table_name,ordinal_position,column_name,column_type,column_default,is_nullable,character_set_name,collation_name,column_key,extra FROM information_schema.columns WHERE table_schema='$Schema' ORDER BY table_name,ordinal_position",
        "SELECT table_name,index_name,non_unique,seq_in_index,column_name,collation,sub_part,index_type FROM information_schema.statistics WHERE table_schema='$Schema' ORDER BY table_name,index_name,seq_in_index",
        "SELECT table_name,constraint_name,constraint_type,enforced FROM information_schema.table_constraints WHERE table_schema='$Schema' ORDER BY table_name,constraint_name",
        "SELECT Version,Status FROM $Schema.p0_schema_migration ORDER BY Version"
    )){
        $values=@(Invoke-M02Sql $query)
        if(!$values.Count){throw 'Missing structural evidence'}
        Get-ContentDigest ($values -join [char]10)
    }
    return [ordered]@{raw=Get-ContentDigest $text;canonical=Get-ContentDigest $ddl;
        data=Get-ContentDigest ($rows -join [char]10);structureAndMigration=Get-ContentDigest ($sig -join ',');insertBlocks=$rows.Count}
}

$buffers=@{}
$proof=@{}
$report=@()
$active=[Collections.Generic.List[string]]::new()
try {
    foreach($label in 'T6','H6'){
        Set-Location "$PSScriptRoot\$label\Source"
        $mode=if($label -eq 'T6'){'Resume'}else{'Create'}
        . ./tools/m02lab/Lab.ps1 -Action $mode -EnableLocal
        $active.Add($label)
        . ./tools/m02lab/App.ps1
        Confirm-M02Idle
        if($label -eq 'T6'){
            $original=$state.Clone()
        }else{
            foreach($field in 'tag','uuid','port','id','volume','network'){
                if(!$original[$field] -or !$state[$field] -or $state[$field] -eq $original[$field]){throw 'Recovery target isolation failed'}
            }
            if((Invoke-M02Sql "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema IN ('hwjy_m02_main','hwjy_m02_log')") -ne '0'){
                throw 'Restore requires empty target schemas'
            }
            $targetId=$state.id
        }
        foreach($schema in 'hwjy_m02_main','hwjy_m02_log'){
            if($label -eq 'T6'){
                $buffers[$schema]=[IO.MemoryStream]::new()
                Invoke-TrialStream $schema $buffers[$schema]
                $proof[$schema]=Get-TrialProof $schema $buffers[$schema]
            }else{
                Invoke-TrialStream $schema $buffers[$schema] -Restore
                $result=[IO.MemoryStream]::new()
                try {
                    Invoke-TrialStream $schema $result
                    $restored=Get-TrialProof $schema $result
                }finally{$result.Dispose()}
                foreach($field in 'canonical','data','structureAndMigration','insertBlocks'){
                    if($proof[$schema][$field] -cne $restored[$field]){throw "$schema $field mismatch"}
                }
                $report+=[ordered]@{schema=$schema;source=$proof[$schema];restored=$restored;
                    rawEqual=$proof[$schema].raw -ceq $restored.raw;distinctTarget=$true;emptyBeforeRestore=$true}
            }
        }
        Invoke-M02Action Reconcile
        Confirm-M02Idle
    }
    $report | ConvertTo-Json -Depth 5 | Set-Content "$PSScriptRoot/kit/A06/recovery.json"
}finally{
    foreach($buffer in $buffers.Values){$buffer.Dispose()}
    $stopFailed=$false
    foreach($label in $active){
        Set-Location "$PSScriptRoot\$label\Source"
        & pwsh -NoProfile -File tools/m02lab/Lab.ps1 -Action Pause -EnableLocal
        if($LASTEXITCODE){$stopFailed=$true}
    }
    if($stopFailed){throw 'Check source and recovery database exit'}
}
Write-Host 'A06 restore and reconciliation passed. Both instances stopped.'
