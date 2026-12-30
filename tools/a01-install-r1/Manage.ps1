#requires -Version 7.5
[CmdletBinding()]
param(
 [ValidateSet('Verify','Expand','Install','Start','Check','Stop','Accept','Gate')][string]$Action='Verify',
 [ValidateSet('All','A03','A04','A05','A06')][string]$Module='All',
 [ValidatePattern('^(F|Run[0-9a-zA-Z_-]{1,16})$')][string]$Run='F',
 [string]$MySqlBinaryDirectory='D:\Code\HWJY\PUB01\scratch\mysql\mysql-8.4.11-winx64\bin'
)
$ErrorActionPreference='Stop'
$base=(Get-Item -LiteralPath $PSScriptRoot).FullName
if(!$IsWindows -or $base -notmatch '^D:\\Code\\HWJY\\I01(\\[a-zA-Z0-9_-]+)?$' -or (Test-Path "$base/.git")){ throw 'Use the original local I01 path or an isolated child directory' }
foreach($folder in @($base,"$base\$Run")){
 if((Test-Path -LiteralPath $folder) -and ((Get-Item -LiteralPath $folder -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unexpected reparse point'}
}
$ids=if ($Module -eq 'All') {@(3,4,5,6)} else {@([int]$Module.Substring(2))}
function Confirm-Archive {
 if((Get-FileHash "$base\Unified.zip").Hash -ne 'ed754dbda9323d737d4e2ca210ec74069c83ec6c7bbc6779b9f8376153e1ee00' -or (Get-FileHash "$base\Unified.json").Hash -ne '83e69b3010e55260a964153231f08e4a0d2a4cc4fd01977dcd5e86bc31ebf55b'){throw 'Unified digest mismatch'}
 if((Get-FileHash "$base\baseline.json").Hash -ne '405EE91C9AA7CFF09E408113F97DFF3CAD07038F825D26BED04BC783F9C23325'){throw 'A04 baseline digest mismatch'}
 $index=Get-Content "$base\Unified.json" -Raw -Encoding utf8 | ConvertFrom-Json -AsHashtable
 $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
 $zip=[IO.Compression.ZipFile]::OpenRead("$base\Unified.zip")
 try {
  if($index.Count -ne 1734 -or $zip.Entries.Count -ne 1734){throw 'Unexpected archive count'}
  foreach($entry in $zip.Entries) {
   $name=$entry.FullName
   if(!$seen.Add($name) -or $name -match '(^/|\\|:|(^|/)\.\.?(/|$))' -or !$index.Contains($name)){throw 'Invalid archive entry'}
   $stream=$entry.Open()
   try {if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) -ne $index[$name]){throw "File mismatch $name"}} finally {$stream.Dispose()}
  }
 }finally{$zip.Dispose()}
 Write-Host 'Unified.zip 1734/1734 OK'
}
function Expand-Isolated([string]$folder){
 if(Test-Path -LiteralPath $folder){throw 'Fresh directory required'}
 $null=New-Item -ItemType Directory -Path $folder
 [IO.Compression.ZipFile]::ExtractToDirectory("$base\Unified.zip","$folder\Source")
 if($folder.EndsWith('\T4')){Copy-Item -LiteralPath "$base\baseline.json" -Destination $folder}
}
function Invoke-Local([int]$id,[string]$step) {
 $root=if($Run -eq 'F' -and $id -eq 6){"$base\F6"}else{"$base\$Run\T$id"}
 if ($step -eq 'Expand'){Expand-Isolated $root; return}
 if ($step -eq 'Install' -and !(Test-Path -LiteralPath $root)){Expand-Isolated $root}
 $tool=if($id -lt 5){"$base\local34.ps1"}else{"$base\local$id.ps1"}
 if(!(Test-Path -LiteralPath "$root\Source\src\ZhonTai.sln") -or (Test-Path "$root\Source\.git")){throw "Missing isolated A0$id instance"}
 if($step -eq 'Start'){
  $loc=switch($id){3{'Lab/proof.json'}4{'private/state.json'}5{'Lab/instance.json'}6{if($Run -eq 'F'){'Lab/state.json'}else{'A06Runtime/Lab/state.json'}}}
  $state=Get-Content -LiteralPath "$root/$loc" -Raw | ConvertFrom-Json
  $ports=@($state.psobject.Properties | Where-Object {$_.Name -match '^(api|web|grpc|db)?(port)?$' -and $_.Value -is [long]} | ForEach-Object {[int]$_.Value})
  if($ports.Count -lt 2){throw 'Invalid isolated ports'}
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
 $proc=Start-Process -FilePath pwsh -WorkingDirectory "$root\Source" -ArgumentList @('-NoProfile','-File',$tool,'-Root',$root,'-Action',$step) -PassThru -WindowStyle Hidden -RedirectStandardOutput "$log.log" -RedirectStandardError "$log.err"
 $proc.WaitForExit()
 $rc=$proc.ExitCode
 [ordered]@{module="A0$id";action=$step;run=$Run;started=$t;ended=Get-Date;exit=$rc;script=(Get-FileHash $tool).Hash}|ConvertTo-Json -Compress|Add-Content "$session\steps.jsonl"
 Write-Host "A0$id $step exit=$rc"
 if($rc){throw "A0$id $step failed. Local log $log.err"}
 if($step -eq 'Start' -or $step -eq 'Check'){
  foreach($line in (Get-Content "$log.log")){foreach($m in [regex]::Matches($line,'https?://127\.0\.0\.1:\d{2,5}\b')){Write-Host $m.Value}}
 }
}
if($Action -ne 'Stop'){Confirm-Archive}
if($Action -eq 'Verify'){return}
if($Run -eq 'F' -and $Action -in 'Install','Expand'){throw 'Use -Run Run01 or another fresh name'}
if($Action -in 'Install','Gate' -and [IO.DriveInfo]::new('D').AvailableFreeSpace -lt $(if($Module -eq 'All' -and $Action -eq 'Install'){10GB}else{4GB})){throw 'Insufficient space for a fresh offline build'}
$guard=[Threading.Mutex]::new($false,'Local\HWJY-I01-Manage')
$held=$false
try {
 try {$held=$guard.WaitOne(0)}catch [Threading.AbandonedMutexException]{$held=$true}
 if(!$held){throw 'Another I01 command is in progress'}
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
 $started=[Collections.Generic.List[int]]::new()
 $errors=[Collections.Generic.List[string]]::new()
 if($Action -in 'Start','Accept'){
   if($Module -eq 'All'){$ids=@(5,3,4,6)}
   try{
    foreach($i in $ids){Invoke-Local $i Start;$started.Add($i)}
    foreach($i in $ids){Invoke-Local $i Check}
   }catch{$errors.Add($_.Exception.Message)}
   if($errors.Count -or $Action -eq 'Accept'){
    $started.Reverse()
    foreach($i in $started){try{Invoke-Local $i Stop}catch{$errors.Add($_.Exception.Message)}}
   }
 }else{
   if($Action -eq 'Stop'){$ids=@($ids|Sort-Object -Descending)}
   foreach($i in $ids){try{Invoke-Local $i $Action}catch{$errors.Add($_.Exception.Message)}}
 }
 if($errors.Count){throw ($errors -join [Environment]::NewLine)}
}finally{if($held){$guard.ReleaseMutex()};$guard.Dispose()}
