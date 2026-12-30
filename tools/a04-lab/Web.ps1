param([ValidateSet('Start','Stop')][string]$Action='Start')
$ErrorActionPreference='Stop'
$root=(Resolve-Path .).Path
$lab=(Resolve-Path ../private).Path
$state=Get-Content "$lab/state.json" -Raw | ConvertFrom-Json
$path="$lab/web.json"
if ($state.name -notmatch '^a04d03-[a-f0-9]{14}$' -or $state.webPort -lt 36000 -or $state.apiPort -lt 36000) {throw 'A04 state required'}
if ($Action -eq 'Stop'){
    $record=Get-Content $path -Raw | ConvertFrom-Json
    $p=Get-Process -Id $record.pid -ErrorAction SilentlyContinue
    if (!$p){return}
    $listener=Get-NetTCPConnection -OwningProcess $p.Id -State Listen
    if ($record.start -ne $p.StartTime.ToUniversalTime().Ticks.ToString() -or $p.Name -ne 'node' -or
        $record.name -ne $state.name -or $listener.LocalPort -ne $state.webPort -or $listener.LocalAddress -ne '127.0.0.1'){throw 'Unexpected web identity'}
    Stop-Process -InputObject $p
    if (!$p.WaitForExit(10000)){throw 'Web stop failed'}
    Write-Output 'owned web stopped'
    return
}
$env:VITE_API_URL="http://127.0.0.1:$($state.apiPort)"
$env:VITE_OPEN='false'
$env:VITE_PORT="$($state.webPort)"
# Existing Vite-only switch disables the external proxy and generated declarations.
$env:HWJY_G1_LOCAL='lab'
$p=Start-Process -FilePath node -ArgumentList @('node_modules/vite/bin/vite.js','--host','127.0.0.1','--strictPort','--port',"$($state.webPort)") -WorkingDirectory "$root/ui/zhontai.ui.admin.vue3" -WindowStyle Hidden -RedirectStandardOutput "$lab/web.out" -RedirectStandardError "$lab/web.err" -PassThru
@{pid=$p.Id;name=$state.name;start=$p.StartTime.ToUniversalTime().Ticks.ToString()}|ConvertTo-Json|Set-Content $path
foreach($i in 1..40){
    if($p.HasExited){throw 'Vite failed'}
    try {$response=Invoke-WebRequest -NoProxy "http://127.0.0.1:$($state.webPort)/env.config.js" -TimeoutSec 2} catch {$response=$null}
    if ($response.Content -match [regex]::Escape($env:VITE_API_URL)){Write-Output "Web loopback ready $($state.webPort)";return}
    Start-Sleep -Milliseconds 400
}
throw 'Vite config not ready'
