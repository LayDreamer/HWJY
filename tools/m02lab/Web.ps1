[CmdletBinding()]
param([switch]$Stop,[switch]$EnableLocal)
$ErrorActionPreference='Stop'
$src=(Resolve-Path "$PSScriptRoot/../..").Path
$lab=(Resolve-Path "$src/../Lab").Path
$state=Get-Content "$lab/state.json" -Raw | ConvertFrom-Json
if (!$EnableLocal -or $PWD.Path -ne $src -or $state.tag -notmatch 'm02' -or $state.web -lt 20000 -or $state.api -lt 20000) {throw 'Requires isolated M02 state'}
$pidFile="$lab/web.pid.json"
if ($Stop) {
    $record=Get-Content $pidFile -Raw | ConvertFrom-Json
    $p=Get-Process -Id $record.pid
    if ($record.tag -ne $state.tag -or $record.path -ne $p.Path -or $record.ticks -ne $p.StartTime.ToUniversalTime().Ticks.ToString() -or
        $p.ProcessName -ne 'node' -or !(Get-NetTCPConnection -LocalPort $state.web -State Listen -OwningProcess $p.Id)) {throw 'Refusing to stop unrelated web server'}
    Stop-Process -InputObject $p
    if (!$p.WaitForExit(10000)) {throw 'Web stop failed'}
    Write-Host 'M02 Web stopped'
    return
}
if ($state.web -in [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port) {throw 'Web port busy'}
$env:VITE_OPEN='false'
$env:VITE_API_URL="http://127.0.0.1:$($state.api)"
$web="$src/ui/zhontai.ui.admin.vue3"
$p=Start-Process -FilePath node -ArgumentList @('node_modules/vite/bin/vite.js','--host','127.0.0.1','--port',$state.web,'--strictPort') -WorkingDirectory $web -WindowStyle Hidden -PassThru -RedirectStandardOutput "$lab/web.out" -RedirectStandardError "$lab/web.err"
$expectedPath=[IO.Path]::GetFullPath((Get-Command -CommandType Application node.exe | Select-Object -First 1).Source)
$launchTicks=$p.StartTime.ToUniversalTime().Ticks.ToString()
for($attempt=0;$attempt -lt 40 -and !$p.Path -and !$p.HasExited;$attempt++){
    Start-Sleep -Milliseconds 50
    $p.Refresh()
}
if(!$expectedPath -or $p.HasExited -or $p.Path -ne $expectedPath -or
   $p.StartTime.ToUniversalTime().Ticks.ToString() -ne $launchTicks){
    # This is the original Start-Process handle. Do not leave an unrecorded child.
    if(!$p.HasExited -and $p.StartTime.ToUniversalTime().Ticks.ToString() -eq $launchTicks){
        Stop-Process -InputObject $p -ErrorAction Stop
        if(!$p.WaitForExit(15000)){throw 'Unconfirmed child shutdown'}
    }
    throw 'Unverified Web process image'
}
@{tag=$state.tag;pid=$p.Id;path=$p.Path;ticks=$launchTicks} | ConvertTo-Json | Set-Content $pidFile
for ($attempt=0;$attempt -lt 50;$attempt++) {
  if ($p.HasExited) {throw 'M02 Web startup failed'}
  try {
    $config=Invoke-WebRequest "http://127.0.0.1:$($state.web)/env.config.js" -NoProxy -TimeoutSec 2
    if ($config.Content.Contains($env:VITE_API_URL)) {Write-Host "M02 Web http://127.0.0.1:$($state.web)"; return}
  } catch {}
  Start-Sleep -Milliseconds 500
}
throw 'M02 Web timeout'
