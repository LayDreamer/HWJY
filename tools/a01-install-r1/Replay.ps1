#requires -Version 7.5
[CmdletBinding()]
param([Parameter(Mandatory)][ValidatePattern('^Run[a-zA-Z0-9_-]{1,12}$')][string]$Run,[switch]$Execute)
$ErrorActionPreference='Stop'
$dest="$PSScriptRoot\$Run"
if(Test-Path -LiteralPath $dest){throw 'A new rehearsal directory is required. Use a fresh run name.'}
if($env:DOCKER_HOST -or $env:HWJY_I01 -or $env:HWJY_G1_LOCAL -or $env:HWJY_FORMAL_PROFILE -or $env:HWJY_PUB01 -or $env:ADMINCORE_ENABLE_P0_ACCEPTANCE_FIXTURES){throw 'Requires an isolated local PowerShell session'}
& pwsh -NoProfile -File "$PSScriptRoot\Manage.ps1" -Action Verify
if($LASTEXITCODE){throw 'Verify failed'}
if($Execute -and [IO.DriveInfo]::new('D').AvailableFreeSpace -lt 24GB){throw 'Reserve 24 GiB for seven clean exports, builds, browsers and logs'}
$null=New-Item -ItemType Directory -Path $dest
foreach($item in 'accept5.ps1','recover5.ps1','accept6.ps1','matrix.py','trial34.ps1','web34.ps1','joint.ps1','recover34.py','inputs.py','StopTrace.ps1'){
 Copy-Item -LiteralPath "$PSScriptRoot\$item" -Destination $dest -ErrorAction Stop
}
foreach($item in 'T3','T4','T3j','T4j','T5','T5R','T6'){
 [IO.Compression.ZipFile]::ExtractToDirectory("$PSScriptRoot\Unified.zip","$dest\$item\Source")
 if($item -like 'T4*'){Copy-Item -LiteralPath "$PSScriptRoot\baseline.json" -Destination "$dest\$item"}
}
if(!$Execute){Write-Host "Prepared seven separate exports at $dest. No services started.";return}
if((docker context show) -ne 'desktop-linux' -or (docker context inspect desktop-linux --format '{{.Endpoints.docker.Host}}') -ne 'npipe:////./pipe/dockerDesktopLinuxEngine'){throw 'Local desktop-linux required'}
$env:PYTHONUTF8='1'
$env:PYTHONDONTWRITEBYTECODE='1'
function Invoke-Replay([string]$which,[string]$scriptName,[string[]]$arguments){
 $folder="$dest\$which\Source"
 $name="$dest\$which-$([guid]::NewGuid().ToString('N'))"
 $cmd=@('-NoProfile','-File',"$dest\$scriptName")+$arguments
 $proc=Start-Process -FilePath pwsh -ArgumentList $cmd -WorkingDirectory $folder -PassThru -WindowStyle Hidden -RedirectStandardOutput "$name.log" -RedirectStandardError "$name.err"
 $proc.WaitForExit()
 [ordered]@{folder=$which;script=$scriptName;args=$arguments;exit=$proc.ExitCode;log=$name}|ConvertTo-Json -Compress | Add-Content "$dest\run.jsonl"
 if($proc.ExitCode){throw "$scriptName failed, see $name.err"}
}
function Test-TrialRoutes([string]$which){
 Push-Location $dest
 try {python -B matrix.py $which;if($LASTEXITCODE){throw "Bad $which schema"}}finally{Pop-Location}
}
$failures=[Collections.Generic.List[string]]::new()
foreach($trial in 'T3','T4'){
 try {
  if($trial -eq 'T3'){
   Invoke-Replay T3 trial34.ps1 @('T3','Build,New,Init,Init,Empty,Verify,Default,Stop,Start')
   Test-TrialRoutes T3
   Invoke-Replay T3 web34.ps1 @('T3','Generate,Web,Sessions,Stop,Refuse,Audit,Recovery')
  }else{
   Invoke-Replay T4 trial34.ps1 @('T4','Build,Init,Install,Install,Check,ClosedProbe,Start,WebOn')
   Test-TrialRoutes T4
   Invoke-Replay T4 web34.ps1 @('T4','Generate,Web,Sessions,WebOff,StopHost,LogCheck,Before,RejectRollback,Recovery')
  }
 }catch{$failures.Add($_.Exception.Message)}
 finally{
  if($trial -eq 'T3' -and (Test-Path "$dest\T3\Lab\proof.json")){Invoke-Replay T3 trial34.ps1 @('T3','Stop,StopDb')}
  if($trial -eq 'T4' -and (Test-Path "$dest\T4\private\state.json")){
   if(Test-Path "$dest\T4\private\web.json"){Invoke-Replay T4 trial34.ps1 @('T4','WebOff')}
   Invoke-Replay T4 trial34.ps1 @('T4','Stop')
  }
 }
}
try {
 Invoke-Replay T3j joint.ps1 @('T3j','Build,New,Init,Start,Generate')
 Invoke-Replay T4j joint.ps1 @('T4j','Build,Init,Install,Start')
 Test-TrialRoutes T3j
 Test-TrialRoutes T4j
 Invoke-Replay T5 accept5.ps1 @('-Run',$dest,'-Phase','All')
 Invoke-Replay T5 accept5.ps1 @('-Run',$dest,'-Phase','Recover')
}catch{$failures.Add($_.Exception.Message)}
finally{
 try{if(Test-Path "$dest\T3j\Lab\proof.json"){Invoke-Replay T3j joint.ps1 @('T3j','Stop,Verify,StopDb')}}
 finally{if(Test-Path "$dest\T4j\private\state.json"){Invoke-Replay T4j joint.ps1 @('T4j','Stop')}}
}
try{Invoke-Replay T6 accept6.ps1 @('-Run','T6','-EnableLocal')}catch{$failures.Add($_.Exception.Message)}
if($failures.Count){throw ($failures -join [Environment]::NewLine)}
Write-Host 'Completed local business rehearsal'
