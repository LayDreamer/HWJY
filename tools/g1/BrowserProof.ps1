if(!$tag -or $profile.apiPort -ne 18602 -or !$apiProcess -or $apiProcess.HasExited){throw 'Use FormalProof'}
$webPort=18601
if($webPort -in [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port){throw 'Busy web port'}
$env:VITE_API_URL=$api
$env:VITE_OPEN='false'
$env:VITE_G1_LOCAL_MOCK='true'
$env:HWJY_G1_LOCAL='lab'
try{
 $webProcess=Start-Process node -ArgumentList 'node_modules/vite/bin/vite.js','--host','127.0.0.1','--port',$webPort,'--strictPort' -PassThru -WindowStyle Hidden -WorkingDirectory "$pwd/ui/zhontai.ui.admin.vue3" -RedirectStandardOutput "$dir/web.log" -RedirectStandardError "$dir/web.err"
 for($i=0;$i -lt 50;$i++){
  if($webProcess.HasExited){throw 'Vite exit'}
  try{if((Invoke-WebRequest 'http://127.0.0.1:18601/env.config.js' -NoProxy -TimeoutSec 2).Content.Contains($api)){break}}catch{}
  Start-Sleep -Milliseconds 400
 }
 if($i -eq 50){throw 'Vite readiness'}
 $accounts.operator | node "$PSScriptRoot/ready-browser.cjs"
 if($LASTEXITCODE){throw 'G1 browser'}
}finally{
 $env:HWJY_G1_LOCAL=$null
 if($webProcess -and !$webProcess.HasExited){$webProcess.Kill($true);$webProcess.WaitForExit()}
}