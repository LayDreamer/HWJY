# Dot-sourced only from FormalProof, never consumes a retained database.
if(!$AgentDirectory -or !$tag -or $env:PROOF_ODS_UUID -ne $servers.ods.uuid -or $servers.control.uuid -eq $servers.ods.uuid){throw 'Isolated proof only'}
$socket="$dir/a"
$env:HWJY_G1_SOCKET=$socket
$agentCfg=@{enabled=$true;approval=$profile.approval;organization=$profile.organization;ods=$profile.ods;sources=$profile.sources
 connections=$agentConnections}
function Start-ProofAgent($name,$action,$cfg,$seconds=180){
 $location="$dir/$name.json"
 $cfg|ConvertTo-Json -Compress -Depth 20|Set-Content $location -Encoding utf8NoBOM
 $start=[Diagnostics.ProcessStartInfo]::new((Get-Command dotnet).Source)
 $start.UseShellExecute=$false
 $start.CreateNoWindow=$true
 $start.WorkingDirectory=$AgentDirectory
 foreach($key in @($start.Environment.Keys)){
  if($key -match '^(HWJY_|MYSQL|PROOF_|ADMINCORE_|ASPNETCORE_)'){$null=$start.Environment.Remove($key)}
 }
 foreach($b in $cfg.connections){
  $start.Environment[$b.secretRef]=$agentSecrets[$b.secretRef]
  $start.Environment[$b.trustRef]=if($b.database -eq 'hw_ods'){"$dir/ods.pem"}else{"$dir/source.pem"}
 }
 $start.Environment['HWJY_G1_CHANNEL']=$env:HWJY_G1_CHANNEL
 $start.Environment['HWJY_AGENT_PROFILE']=$location
 $start.Environment['HWJY_AGENT_SHA256']=(Get-FileHash $location).Hash.ToLowerInvariant()
 $start.Environment['HWJY_G1_SOCKET']=$socket
 $start.Environment['HWJY_AGENT_SECONDS']="$seconds"
 $start.ArgumentList.Add('HWJY.Collector.Nanda.Agent.dll')
 $start.ArgumentList.Add($action)
 $start.RedirectStandardError=$true
 $start.RedirectStandardOutput=$true
 $proc=[Diagnostics.Process]::Start($start)
 if($action -eq '--serve'){
  $script:agentProcess=$proc
  $script:output=$proc.StandardOutput.ReadToEndAsync()
  $script:errors=$proc.StandardError.ReadToEndAsync()
  for($i=0;$i -lt 200;$i++){
   if($proc.HasExited){throw "Agent failed $($errors.Result)"}
   if((Test-Path "$socket.json") -and (Get-Content "$socket.json" -Raw|ConvertFrom-Json).pid -eq $proc.Id){return}
   Start-Sleep -Milliseconds 100
  }
  throw 'Agent startup timeout'
 }
 if(!$proc.WaitForExit(30000)){$proc.Kill();throw 'Preflight timeout'}
 return "$($proc.ExitCode) $($proc.StandardError.ReadToEnd().Trim())"
}
function Stop-ProofAgent {
 New-Item "$socket.stop" -ItemType File |Out-Null
 if(!$agentProcess.WaitForExit(15000) -or $agentProcess.ExitCode -or (Get-Content "$socket.json" -Raw|ConvertFrom-Json).state -ne 'Stopped'){throw 'Graceful stop'}
 $output.Result >> "$dir/agent.log"
 Write-Host 'Agent stopped gracefully PASS'
}
$probe=@(& dotnet "$AgentDirectory/HWJY.Collector.Nanda.Agent.dll" --check 2>&1)
if($LASTEXITCODE -ne 1 -or $probe -notmatch 'G1.Environment'){throw 'Missing configuration accepted'}
Write-Host 'Missing agent configuration denied PASS'
if((Start-ProofAgent baseline --check $agentCfg) -ne '0 '){throw "Agent grants check failed $((Start-ProofAgent diagnostic --check $agentCfg))"}
$binding=$agentCfg.connections[0]
$correct=$binding.serverId
try{
 $wrongServer=[guid]::NewGuid().ToString()
 foreach($b in $agentCfg.connections|Where-Object database -eq $binding.database){$b.serverId=$wrongServer}
 if((Start-ProofAgent wrong --check $agentCfg) -notmatch '^1 G1.Identity'){throw 'Agent UUID rejection'}
}finally{foreach($b in $agentCfg.connections|Where-Object database -eq $binding.database){$b.serverId=$correct}}
# New disposable negative identities, never change privileges of a running identity.
foreach($case in 'extra','missing','view'){
 $negative=$agentCfg|ConvertTo-Json -Depth 20|ConvertFrom-Json -AsHashtable
 $masterCfg=$negative.sources|Where-Object group -eq master
 $masterCfg.alias="nd_$case"
 foreach($binding in $negative.connections|Where-Object role -match 'nd_master'){
  $binding.role=$binding.user=$binding.role.Replace('nd_master',"nd_$case")
  $grants=''
  if($binding.database -eq 'hw_ods'){
   $instanceId=$odb
   foreach($proc in 'claim','renew','stage','fail','publish'){$grants+="GRANT EXECUTE ON PROCEDURE hw_ods.sp_nd_$proc TO '$($binding.user)'@'%';"}
   if($case -eq 'extra'){$grants+="GRANT SELECT ON hw_ods.int_run TO '$($binding.user)'@'%';"}
  }else{
   $instanceId=$sdb
   if($case -eq 'extra'){foreach($table in $masterCfg.objects.Keys){$grants+="GRANT SELECT ON hwjy_nd_history.``$table`` TO '$($binding.user)'@'%';"}}
   if($case -eq 'view'){$grants="GRANT SHOW VIEW ON hwjy_nd_history.* TO '$($binding.user)'@'%';"}
  }
  $binding.secretRef="HWJY_SECRET_"+$binding.role.ToUpperInvariant()
  $agentSecrets[$binding.secretRef]=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
  Invoke-ProofSql $instanceId "CREATE USER '$($binding.user)'@'%' IDENTIFIED BY '$($agentSecrets[$binding.secretRef])' REQUIRE SSL;$grants"
 }
 $expected=@{extra='G1.Grants';missing='MySQL.1044';view='G1.ReadOnly'}[$case]
 $actual=Start-ProofAgent $case --check $negative
 if($actual -cne "1 $expected"){throw "Expected $case rejection $actual"}
 Write-Host "Denied $case $expected PASS"
}
Start-ProofAgent agent --serve $agentCfg
Write-Host "Agent published check, wrong UUID, excess privileges, ready pid=$($agentProcess.Id) PASS"