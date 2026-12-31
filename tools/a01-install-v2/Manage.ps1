#requires -Version 7.5
[CmdletBinding()]
param(
 [ValidateSet('Verify','Expand','Install','Start','Check','Stop','Accept','Gate')][string]$Action='Verify',
 [ValidateSet('All','A03','A04','A05','A06')][string]$Module='All',
 [ValidatePattern('^Run[0-9a-zA-Z_-]{1,12}$')][string]$Run='Run1',
 [string]$MySqlBinaryDirectory
)
$ErrorActionPreference='Stop'
$base=(Get-Item -LiteralPath $PSScriptRoot).FullName
if(!$IsWindows -or $base -notmatch '^D:\\Code\\HWJY\\Temp\\A01-INT-02\\[a-zA-Z0-9]{1,8}$'){
 throw 'Use a fresh private batch of 1-8 letters or digits under the A01-INT-02 Temp folder'
}
function Assert-LocalPath([string]$path){
 for($dir=[IO.Path]::GetFullPath($path);$dir;$dir=[IO.Path]::GetDirectoryName($dir)){
  if((Test-Path -LiteralPath $dir) -and (
    ([IO.File]::GetAttributes($dir) -band [IO.FileAttributes]::ReparsePoint) -or
    (Test-Path -LiteralPath "$dir/.git"))){throw 'Unexpected reparse point or working tree'}
 }
}
foreach($folder in @($base,"$base\$Run","$base\Sessions")){Assert-LocalPath $folder}
$ids=if ($Module -eq 'All') {@(3,4,5,6)} else {@([int]$Module.Substring(2))}
function Confirm-Archive {
 $expected=[int]'@COUNT@'
 if((Get-FileHash -LiteralPath "$base\Checksums.json").Hash -ne '@CHECKS@'){throw 'Installer checksums changed'}
 $checks=Get-Content -LiteralPath "$base\Checksums.json" -Raw | ConvertFrom-Json -AsHashtable
 foreach($item in $checks.GetEnumerator()){
  $path="$base\$($item.Key)"
  if(([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint) -or
     (Get-FileHash -LiteralPath $path).Hash -ne $item.Value){throw "Unexpected installer file $($item.Key)"}
 }
 $index=Get-Content -LiteralPath "$base\Unified.json" -Raw | ConvertFrom-Json -AsHashtable
 $baseline=Get-Content -LiteralPath "$base\baseline.json" -Raw | ConvertFrom-Json
 if($baseline.inventorySha256 -ne $checks['Unified.json'] -or $baseline.entries.Count -ne $expected){throw 'A04 baseline mismatch'}
 $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
 $zip=[IO.Compression.ZipFile]::OpenRead("$base\Unified.zip")
 try {
  if($index.Count -ne $expected -or $zip.Entries.Count -ne $expected){throw 'Unexpected archive count'}
  $n=0
  foreach($entry in $zip.Entries) {
   $name=$entry.FullName
   $row=$baseline.entries[$n++]
   if(!$seen.Add($name) -or $name -match '(^/|\\|:|(^|/)\.\.?(/|$))' -or !$index.Contains($name) -or
      $row.file -cne $name -or $row.size -ne $entry.Length -or $row.sha256 -ne $index[$name]){
    throw 'Invalid archive entry'
   }
   $stream=$entry.Open()
   try {if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) -ne $index[$name]){throw "File mismatch $name"}} finally {$stream.Dispose()}
  }
 }finally{$zip.Dispose()}
 Write-Host "Unified.zip $n/$expected OK manifest=$($checks['Unified.json'])"
}
function Expand-Isolated([string]$folder){
 if(Test-Path -LiteralPath $folder){throw 'Fresh directory required'}
 $null=New-Item -ItemType Directory -Path $folder
 [IO.Compression.ZipFile]::ExtractToDirectory("$base\Unified.zip","$folder\Source")
 if($folder.EndsWith('\T4')){Copy-Item -LiteralPath "$base\baseline.json" -Destination $folder}
}
# Journal lives outside the immutable release. Only enlist after all preflight checks.
function Save-StartRecord($record) {
 $record.updated=[DateTime]::UtcNow.ToString('o')
 $path="$base\Sessions\$Run-T$($record.module).json"
 $json=$record|ConvertTo-Json -Compress
 [IO.File]::WriteAllText("$path.$PID.tmp",$json)
 [IO.File]::Move("$path.$PID.tmp",$path,$true)
 Add-Content -LiteralPath "$session\lifecycle.jsonl" -Value $json
}
function Get-StartSnapshot([int]$id) {
 $folder=if($Run -eq 'F' -and $id -eq 6){"$base\F6"}else{"$base\$Run\T$id"}
 $rel=switch($id){3{'Lab/proof.json'}4{'private/state.json'}5{'Lab/instance.json'}6{if($Run -eq 'F'){'Lab/state.json'}else{'A06Runtime/Lab/state.json'}}}
 $path="$folder/$rel"
 $p=Get-Content -LiteralPath $path -Raw|ConvertFrom-Json
 if($p.id -cnotmatch '^[a-f0-9]{64}$'){throw "A0$id invalid database identity"}
 $ct=(docker inspect --type container $p.id|ConvertFrom-Json)[0]
 if($LASTEXITCODE -or $ct.Id -cne $p.id -or $ct.State.Status -notin 'running','exited'){throw "A0$id unknown database"}
 # Module-specific scripts also verify labels, mounts and process records before any stop.
 $ports=@($p.psobject.Properties|Where-Object {$_.Name -match '^(api|web|grpc|db)?(port)?$' -and $_.Value -is [long]}|ForEach-Object {[int]$_.Value})
 if($id -eq 3){$ports+=[int]$p.api+1}
 if($ports.Count -lt 2){throw "A0$id missing ports"}
 $used=[Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port
 $volume=($ct.Mounts|Where-Object Destination -eq '/var/lib/mysql').Name
 if(!$volume){throw "A0$id missing data mount"}
 @{module=$id;container=$p.id;volume=$volume;image=$ct.Image;status=$ct.State.Status;busy=@($ports|Where-Object {$_ -in $used});ports=$ports;file=(Get-FileHash $path).Hash;phase='snapshot'}
}
function Stop-Enlisted([int]$id,[switch]$Explicit) {
 $path="$base\Sessions\$Run-T$id.json"
 $prior=if(Test-Path $path){Get-Content $path -Raw|ConvertFrom-Json -AsHashtable}
 $now=Get-StartSnapshot $id
 if($prior -and $prior.phase -in 'starting','running','pending'){
   foreach($key in 'container','image','volume','file'){
     if($prior[$key] -cne $now[$key]){throw "A0$id identity changed. Compare lifecycle.jsonl and retained instance before retry."}
   }
   if($prior.child){
    $child=Get-Process -Id $prior.child -ErrorAction SilentlyContinue
    if($child -and $child.StartTime.ToUniversalTime().Ticks.ToString() -eq $prior.ticks){throw "A0$id launcher still active. Wait and retry Stop."}
   }
   $now=$prior
 }elseif(!$Explicit){return}
 try{
   $current=Get-StartSnapshot $id
   if($current.status -ne 'exited' -or $current.busy.Count){Invoke-Local $id Stop}
   $current=Get-StartSnapshot $id
   if($current.status -ne 'exited' -or $current.busy.Count){throw "A0$id not drained"}
   $now.phase='stopped'
 }catch{
   $now.phase='pending'
   $now.errorType=$_.Exception.GetType().Name
   throw "A0$id cleanup pending. Inspect $session and owned PID records. Retry Stop -Module A0$id after confirming identity."
 }finally{Save-StartRecord $now}
}
function Invoke-ManagedModules {
 $started=[Collections.Generic.List[int]]::new()
 $errors=[Collections.Generic.List[string]]::new()
 if($Module -eq 'All'){$ids=@(5,3,4,6)}else{$ids=@([int]$Module.Substring(2))}
 if($Action -in 'Start','Accept'){
   try{
    foreach($i in $ids){
      $record=Get-StartSnapshot $i
      $record|ConvertTo-Json -Compress|Add-Content "$session\before.jsonl"
      $path="$base\Sessions\$Run-T$i.json"
      if(Test-Path $path){
        $old=Get-Content $path -Raw|ConvertFrom-Json
        if($old.phase -in 'starting','pending'){throw "A0$i incomplete. Use Stop -Module A0$i first."}
      }
      if($record.status -eq 'running' -or $record.busy.Count){
        if($record.status -ne 'running'){throw "A0$i port in use. No takeover."}
        Invoke-Local $i Check
        continue
      }
      Invoke-Local $i Start
      $record.phase='running'
      Save-StartRecord $record
    }
    foreach($i in $ids){Invoke-Local $i Check}
   }catch{$errors.Add($_.Exception.Message)}
   if($errors.Count -or $Action -eq 'Accept'){
    $started.Reverse()
    foreach($i in $started){try{Stop-Enlisted $i}catch{$errors.Add($_.Exception.Message)}}
   }
 }else{
   if($Action -eq 'Stop'){[array]::Reverse($ids)}
   foreach($i in $ids){try{if($Action -eq 'Stop'){Stop-Enlisted $i -Explicit}else{Invoke-Local $i $Action}}catch{$errors.Add($_.Exception.Message)}}
 }
 if($errors.Count){throw ($errors -join [Environment]::NewLine)}
}

function Invoke-Local([int]$id,[string]$step) {
 $root="$base\$Run\T$id"
 Assert-LocalPath "$root\Source"
 if ($step -eq 'Expand'){Expand-Isolated $root; return}
 if ($step -eq 'Install' -and !(Test-Path -LiteralPath $root)){Expand-Isolated $root}
 $tool=if($id -lt 5){"$base\local34.ps1"}else{"$base\local$id.ps1"}
 if(!(Test-Path -LiteralPath "$root\Source\src\ZhonTai.sln") -or (Test-Path "$root\Source\.git")){throw "Missing isolated A0$id instance"}
 if($step -eq 'Start'){
  $loc=switch($id){3{'Lab/proof.json'}4{'private/state.json'}5{'Lab/instance.json'}6{'A06Runtime/Lab/state.json'}}
  $state=Get-Content -LiteralPath "$root/$loc" -Raw | ConvertFrom-Json
  $ports=@($state.psobject.Properties | Where-Object {$_.Name -match '^(api|web|grpc|db)?(port)?$' -and $_.Value -is [long]} | ForEach-Object {[int]$_.Value})
  if($ports.Count -lt 2){throw 'Invalid isolated ports'}
  if($id -eq 3){$ports+=([int]$state.api + 1)}
  $deadline=(Get-Date).AddSeconds(270)
  do {
    $net=[Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties()
    if(@($net.GetActiveTcpListeners() | Where-Object Port -in $ports).Count){throw "A0$id reserved port is listening. No takeover."}
    $busy=@($net.GetActiveTcpConnections() | Where-Object {$_.LocalEndPoint.Port -in $ports})
    if(!$busy.Count){break}
    if((Get-Date) -gt $deadline){throw "A0$id port still in use"}
    Write-Host "A0$id waiting for TCP sessions to drain"
    Start-Sleep -Seconds 5
  }while($true)
 }
 $t=Get-Date
 $log="$session\A0$id-$step"
 if($step -eq 'Start'){
  $fresh=Get-StartSnapshot $id
  if($fresh.file -ne $record.file -or $fresh.container -ne $record.container -or $fresh.status -ne 'exited' -or $fresh.busy.Count){throw 'Changed before launch'}
  $record.phase='starting'
  Save-StartRecord $record
  $started.Add($id)
 }
 $proc=Start-Process -FilePath pwsh -WorkingDirectory "$root\Source" -ArgumentList @('-NoProfile','-File',$tool,'-Root',$root,'-Action',$step) -PassThru -WindowStyle Hidden -RedirectStandardOutput "$log.log" -RedirectStandardError "$log.err"
 if($step -eq 'Start'){
  $record.child=$proc.Id
  $record.ticks=$proc.StartTime.ToUniversalTime().Ticks.ToString()
  Save-StartRecord $record
  if(!$proc.WaitForExit(600000)){
   if(!$proc.HasExited){$proc.Kill($true);$null=$proc.WaitForExit(15000)}
   throw "A0$id startup timeout. Inspect $session"
  }
 }else{$proc.WaitForExit()}
 $rc=$proc.ExitCode
 [ordered]@{module="A0$id";action=$step;run=$Run;started=$t;ended=Get-Date;exit=$rc;script=(Get-FileHash $tool).Hash}|ConvertTo-Json -Compress|Add-Content "$session\steps.jsonl"
 Write-Host "A0$id $step exit=$rc"
 if($rc){throw "A0$id $step failed. Local log $log.err"}
 if($step -eq 'Start' -or $step -eq 'Check'){
  foreach($line in (Get-Content "$log.log")){foreach($m in [regex]::Matches($line,'https?://127\.0\.0\.1:\d{2,5}\b')){Write-Host $m.Value}}
 }
}
Confirm-Archive
if($Action -eq 'Verify'){return}
if($Action -eq 'Gate' -and !$MySqlBinaryDirectory){throw 'Specify the trusted local MySQL binary folder explicitly'}
if(Get-ChildItem Env: | Where-Object Name -Match '^(HWJY_|DbConfig__|P0SchemaGuard__|ReliableMessaging__|ASPNETCORE_|DOTNET_ENVIRONMENT|G2_|ADMINCORE_|MYSQL_PWD|DOCKER_HOST|DOCKER_CONTEXT|PYTHONOPTIMIZE)'){
 throw 'Start a clean local session without service or database overrides'
}
if($Action -notin 'Expand','Gate' -and ((docker context show) -ne 'desktop-linux' -or
  (docker context inspect desktop-linux --format '{{.Endpoints.docker.Host}}') -ne 'npipe:////./pipe/dockerDesktopLinuxEngine')){
 throw 'Local desktop-linux required'
}
if($Action -in 'Install','Gate' -and [IO.DriveInfo]::new('D').AvailableFreeSpace -lt $(if($Module -eq 'All' -and $Action -eq 'Install'){10GB}else{4GB})){throw 'Insufficient space for a fresh offline build'}
$guard=[Threading.Mutex]::new($false,'Local\HWJY-A01-INT-02-Manage')
$held=$false
try {
 try {$held=$guard.WaitOne(0)}catch [Threading.AbandonedMutexException]{$held=$true}
 if(!$held){throw 'Another local installation command is in progress'}
 if($Action -in 'Expand','Install'){
  foreach($id in $ids){if(Test-Path -LiteralPath "$base/$Run/T$id"){throw 'Use a fresh module directory'}}
 }
 $session="$base\Sessions\$([DateTime]::Now.ToString('yyyyMMdd-HHmmssfff'))-$PID"
 $null=New-Item -ItemType Directory -Path $session
 Write-Host $session
 if($Action -eq 'Gate'){
  Expand-Isolated "$session\Full"
  Push-Location "$session\Full\Source"
  try{
    & pwsh -NoProfile -File tools/int/Verify.ps1 -MySqlBinaryDirectory $MySqlBinaryDirectory -MySqlWorkingDirectory "$session\MySQL"
    if($LASTEXITCODE){throw 'Full gate failure'}
  } finally {Pop-Location}
  return
 }
 Invoke-ManagedModules
}finally{if($held){$guard.ReleaseMutex()};$guard.Dispose()}
