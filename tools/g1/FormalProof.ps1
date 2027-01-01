# Run from Source in a dedicated pwsh. Disposable, loopback-only, separate ODS.
param([switch]$EnableLocalMock,[string]$AgentDirectory,[switch]$Browser)
$ErrorActionPreference='Stop'
if(!$AgentDirectory -or !$EnableLocalMock -or $env:HWJY_FORMAL_PROFILE -or $env:HWJY_G1_LOCAL -or $env:DOCKER_HOST -or
   (docker --context desktop-linux context inspect desktop-linux --format '{{.Endpoints.docker.Host}}') -ne 'npipe:////./pipe/dockerDesktopLinuxEngine'){throw 'Local Docker only'}
$tag=[guid]::NewGuid().ToString('N')
$root=[IO.Path]::GetFullPath("$pwd/../Temp/HWJY-G1-READY-02")
if($AgentDirectory){
 $AgentDirectory=(Resolve-Path -LiteralPath $AgentDirectory).Path
 if(!$AgentDirectory.StartsWith("$root\") -or !(Test-Path "$AgentDirectory/HWJY.Collector.Nanda.Agent.dll")){throw 'Local publish required'}
 $root=Split-Path $AgentDirectory
}
$dir=[IO.Directory]::CreateDirectory("$root/tls-$tag").FullName
icacls $dir /inheritance:r /grant:r "$([Security.Principal.WindowsIdentity]::GetCurrent().Name):(OI)(CI)F" 'SYSTEM:(OI)(CI)F' | Out-Null
if($LASTEXITCODE){throw 'Private trial directory required'}
Write-Host "TLS batch $tag"
$env:MYSQL_ROOT_PASSWORD=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
$fixturePassword=$env:MYSQL_ROOT_PASSWORD
$env:MYSQL_PWD=$fixturePassword
$servers=@{}
function Invoke-ProofSql($id,$sql) {
 $env:MYSQL_PWD=$fixturePassword
 try {
  $answer=$sql | docker --context desktop-linux exec -i -e MYSQL_PWD $id mysql -uroot -BN --default-character-set=utf8mb4 2>$null
  if($LASTEXITCODE){throw "Fixture SQL failed at $($MyInvocation.ScriptLineNumber)"}
 } finally {$env:MYSQL_PWD=$null}
 return $answer
}
$boot=@'
set -e
umask 077
cd /tmp
openssl req -newkey rsa:2048 -nodes -keyout root.key -x509 -days 2 -subj /CN=lab-CA -out ca.pem 2>/dev/null
openssl req -newkey rsa:2048 -nodes -keyout temp.key -subj /CN=localhost -out cert.csr 2>/dev/null
openssl rsa -in temp.key -out server.key
echo 'subjectAltName=DNS:localhost,IP:127.0.0.1' > ext
openssl x509 -req -days 1 -in cert.csr -CA ca.pem -CAkey root.key -set_serial 29 -out server.crt -extfile ext
chown mysql /tmp/server.key /tmp/server.crt /tmp/ca.pem
exec docker-entrypoint.sh mysqld --ssl-ca=/tmp/ca.pem --ssl-cert=/tmp/server.crt --ssl-key=/tmp/server.key --character-set-server=utf8mb4 --collation-server=utf8mb4_bin
'@
try{
 foreach($k in 'source','control','ods'){
  $img=if($k -eq 'source'){'mysql:5.7.44'}else{'mysql:8.4.11'}
  $id=docker --context desktop-linux run --pull never -d --rm --tmpfs /var/lib/mysql:rw,size=512m --network bridge --label hwjy.task=HWJY-G1-READY-02 --label "hwjy.temporary=$k" --label "hwjy.formal-proof=$tag" --memory 1024m -p 127.0.0.1::3306 -e MYSQL_ROOT_PASSWORD --entrypoint sh $img -c ($boot.Replace([string][char]13,''))
  if($LASTEXITCODE -or $id -notmatch '^[0-9a-f]{64}$'){throw 'Server creation'}
  $servers[$k]=@{id=$id}
  $bind=docker --context desktop-linux port $id 3306/tcp
  if($bind -notmatch '^127\.0\.0\.1:(\d+)$'){throw 'Binding'}
  $servers[$k].port=[int]$Matches[1]
  docker --context desktop-linux inspect $id --format '{{.Id}} {{.Image}} {{.Name}} {{json .HostConfig.Tmpfs}} {{json .NetworkSettings.Ports}}' >> "$dir/instances.txt"
  if($LASTEXITCODE){throw 'Instance evidence unavailable'}
 }
 foreach($k in 'source','control','ods'){
  $id=$servers[$k].id
  for($i=0;$i -lt 48;$i++){
   $uuid=docker --context desktop-linux exec -e MYSQL_PWD $id mysql -uroot '--host=127.0.0.1' -BN -e 'SELECT @@server_uuid' 2>$null
   if(!$LASTEXITCODE -and $uuid -match '^[a-f0-9-]{36}$'){break}
   Start-Sleep 1
  }
  if($i -eq 48){throw "No startup $k"}
  $servers[$k].uuid=$uuid
  docker --context desktop-linux cp "$($id):/tmp/ca.pem" "$dir/$k.pem"
  if($LASTEXITCODE){throw 'CA'}
  Write-Host "Verified $k loopback"
 }
 $sdb=$servers.source.id
 $mdb=$servers.control.id
 $odb=$servers.ods.id
 $env:PROOF_ODS_UUID=$servers.ods.uuid
 Invoke-ProofSql $sdb (Get-Content database/mysql/experiments/collection/access/history.sql -Raw)
 Invoke-ProofSql $sdb (Get-Content database/mysql/experiments/collection/access/history.fixture.sql -Raw)
 $structure=Invoke-ProofSql $sdb "SELECT COUNT(DISTINCT table_name),COUNT(*) FROM information_schema.columns WHERE table_schema='hwjy_nd_history'; SELECT COUNT(DISTINCT table_name,index_name) FROM information_schema.statistics WHERE table_schema='hwjy_nd_history';"
 if($structure[0] -notmatch '^40\s+516$' -or $structure[1] -ne 84){throw 'Physical history contract'}
 Write-Host 'History DDL tables=40 columns=516 indexes=84 PASS'
 Invoke-ProofSql $mdb @"
CREATE DATABASE hw_main COLLATE utf8mb4_0900_bin;
CREATE DATABASE hw_log COLLATE utf8mb4_0900_bin;
"@
 Invoke-ProofSql $odb @"
CREATE DATABASE hw_ods COLLATE utf8mb4_bin;
CREATE USER 'g1_def'@'%' ACCOUNT LOCK;
GRANT SELECT,INSERT,UPDATE,EXECUTE ON hw_ods.* TO 'g1_def'@'%';
"@
 $profile=Get-Content src/collectors/HWJY.Collector.Local/formal.disabled.json -Raw | ConvertFrom-Json -AsHashtable
 $profile.enabled=$true
 $profile.organization=726122800001001
 $profile.approval='TLS-REHEARSAL'
 $profile.main='hw_main'
 $profile.ods='hw_ods'
 $profile.log='hw_log'
 foreach($s in $profile.sources){
  $s.database='hwjy_nd_history'
  $s.company=8308
  foreach($name in @($s.roster.Keys)){
   $s.roster[$name]=@(1)
  }
 }
 foreach($b in $profile.connections){
  $src=$b.database -eq 'source'
  $k=if($src){'source'}elseif($b.database -eq 'ods'){'ods'}else{'control'}
  $b.database=if($src){'hwjy_nd_history'}else{'hw_'+$b.database}
  $b.host='127.0.0.1'
  $b.port=$servers[$k].port
  $b.user=$b.role
  $b.serverId=$servers[$k].uuid
  $b.accountHost='%'
  $pass=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
  [Environment]::SetEnvironmentVariable($b.secretRef,$pass)
  [Environment]::SetEnvironmentVariable($b.trustRef,"$dir/$k.pem")
  $rights=''
  if($src){
   $group=$profile.sources | Where-Object {"g1_$($_.alias)_read" -eq $b.role}
   foreach($table in $group.objects.Keys){$rights+="GRANT SELECT ON hwjy_nd_history.``$table`` TO '$($b.user)'@'%';"}
  }
  Invoke-ProofSql $servers[$k].id "CREATE USER '$($b.user)'@'%' IDENTIFIED BY '$pass' REQUIRE SSL;$rights"
 }
 $agentConnections=@($profile.connections | Where-Object role -Match '^g1_nd_\w+_(read|agent)$')
 $profile.connections=@($profile.connections|Where-Object role -NotMatch '^g1_nd_\w+_(read|agent)$')
 foreach($s in $profile.sources){$s.expectedServer=$servers.source.uuid}
 $agentSecrets=@{}
 foreach($b in $agentConnections){
  $agentSecrets[$b.secretRef]=[Environment]::GetEnvironmentVariable($b.secretRef)
  Remove-Item -LiteralPath "Env:$($b.secretRef)"
 }
 $env:HWJY_CA_SOURCE=$null
 $env:HWJY_G1_CHANNEL=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
 $env:HWJY_FORMAL_PROFILE="$dir/profile.json"
 $profile | ConvertTo-Json -Depth 15 -Compress | Set-Content $env:HWJY_FORMAL_PROFILE -Encoding utf8NoBOM
 $env:HWJY_PROFILE_SHA256=(Get-FileHash $env:HWJY_FORMAL_PROFILE).Hash.ToLowerInvariant()
 $app='tools/Hwjy.G1/bin/R1/Release/net10.0/Hwjy.G1.dll'
 $env:PROOF_UUID=$servers.control.uuid
 foreach($name in 'ADMIN','operator','reviewer','reader','foreignorg'){
  [Environment]::SetEnvironmentVariable("PROOF_$name",[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24)))
 }
 $env:MYSQL_PWD=$fixturePassword
 & dotnet tools/g1/Proof/bin/Release/net10.0/Hwjy.G1.Proof.dll
 if($LASTEXITCODE){throw 'Setup'}
 $env:MYSQL_ROOT_PASSWORD=$null
 $env:MYSQL_PWD=$null
 $accounts=@{}
 foreach($name in 'ADMIN','operator','reviewer','reader','foreignorg'){
  if($name -in 'operator','reviewer'){$accounts[$name]=[Environment]::GetEnvironmentVariable("PROOF_$name")}
  [Environment]::SetEnvironmentVariable("PROOF_$name",$null)
 }
 $sql=@"
GRANT SELECT(Id,UserName,OrgId,TenantId,Enabled,IsDeleted) ON hw_main.base_user TO 'g1_query'@'%','g1_govern'@'%';
GRANT DELETE ON hw_main.std_nd_rebuild TO 'g1_govern'@'%';
GRANT SELECT,INSERT ON hw_log.* TO 'g1_log'@'%';
GRANT EXECUTE ON PROCEDURE hw_ods.sp_nd_schedule TO 'g1_center'@'%';
GRANT SELECT,UPDATE(profile,profile_ref,profile_ver) ON hw_ods.int_source_object TO 'g1_center'@'%';
GRANT SELECT ON hw_ods.int_run TO 'g1_center'@'%';
GRANT SELECT,INSERT,UPDATE ON hw_ods.int_nd_guard TO 'g1_center'@'%';
GRANT SELECT,INSERT,UPDATE(revision) ON hw_ods.int_nd_floor TO 'g1_center'@'%';
GRANT SELECT,INSERT ON hw_ods.int_nd_permit TO 'g1_center'@'%';
GRANT INSERT,UPDATE(state,attempt_no,holder_id,fencing_token,lease_until,confirmed_at) ON hw_ods.int_projection_work TO 'g1_work'@'%';
"@
 foreach($table in 'base_dict','base_org','base_user_org','base_user_role','base_role','base_role_permission','base_permission','base_permission_api','base_api','v_nd_fact','int_nd_access','int_nd_duty'){
  $sql+="GRANT SELECT ON hw_main.$table TO 'g1_query'@'%','g1_govern'@'%';"
 }
 foreach($table in 'pub_worker_lease','std_projection_applied','dq_issue','int_nd_policy_log','mdm_nd_effect','int_nd_policy','int_nd_roster','int_nd_plan','int_nd_setting','int_nd_task','int_nd_command','std_nd_fact','std_nd_slice','mdm_nd_link','std_nd_rebuild'){
  $sql+="GRANT SELECT ON hw_main.$table TO 'g1_query'@'%';GRANT SELECT,INSERT ON hw_main.$table TO 'g1_govern'@'%';"
  if($table -in 'pub_worker_lease','int_nd_plan','int_nd_policy','int_nd_setting','int_nd_task','mdm_nd_link','std_nd_rebuild'){
   $sql+="GRANT UPDATE ON hw_main.$table TO 'g1_govern'@'%';"
  }
 }
 $sql+="GRANT UPDATE(visible,result_ref) ON hw_main.std_projection_applied TO 'g1_govern'@'%';"
 foreach($table in (Invoke-ProofSql $mdb "SELECT table_name FROM information_schema.tables WHERE table_schema='hw_main' AND table_name REGEXP '^(base_|pub_g0_|fs_)'")){
  $sql+="GRANT SELECT,INSERT,UPDATE,DELETE ON hw_main.$table TO 'g1_app'@'%';"
 }
 foreach($table in 'v_nd_history','int_run','int_source_object','ods_batch','int_checkpoint','int_projection_work'){
  $sql+="GRANT SELECT ON hw_ods.$table TO 'g1_work'@'%','g1_ods_query'@'%';"
 }
 foreach($s in $profile.sources){
  foreach($proc in 'claim','renew','stage','fail','publish'){
   $sql+="GRANT EXECUTE ON PROCEDURE hw_ods.sp_nd_$proc TO 'g1_$($s.alias)_agent'@'%';"
  }
 }
 foreach($grant in $sql.Split(';',[StringSplitOptions]::RemoveEmptyEntries)){
  if($grant.Trim()){
   if($grant -match ' ON (PROCEDURE )?hw_ods\.'){$odsGrants+="$grant;"}else{$mainGrants+="$grant;"}
  }
 }
 Invoke-ProofSql $mdb $mainGrants
 Invoke-ProofSql $odb $odsGrants
 if($profile.connections.Count -ne 7 -or (Get-ChildItem Env:HWJY_SECRET_ND_*) -or $env:HWJY_CA_SOURCE){throw 'Source binding leak'}
 . "$PSScriptRoot/AgentProof.ps1"
 try{
  $env:MYSQL_PWD=$fixturePassword
  & dotnet tools/g1/Proof/bin/Release/net10.0/Hwjy.G1.Proof.dll register
  if($LASTEXITCODE){throw 'Registration'}
 }finally{$env:MYSQL_PWD=$null}
 # Test trust before any permission, schema or plan faults. Preflight opens
 # g1_govern first. Check the same live MySQL endpoint and CA independently.
 $ref=($profile.connections | Where-Object role -eq 'g1_govern').trustRef
 $trusted=[Environment]::GetEnvironmentVariable($ref)
 if($trusted -cne "$dir/control.pem" -or (Get-FileHash $trusted).Hash -eq (Get-FileHash "$dir/source.pem").Hash){throw 'CA fixtures'}
 function Confirm-ProofTrust($phase){
  $ca=[Environment]::GetEnvironmentVariable($ref)
  docker --context desktop-linux cp $ca "$($mdb):/tmp/probe-ca.pem"
  if($LASTEXITCODE){throw 'CA probe copy'}
  $probe=@('s_client','-starttls','mysql','-connect','127.0.0.1:3306','-verify_ip','127.0.0.1',
           '-CAfile','/tmp/probe-ca.pem','-verify_return_error','-brief')
  $tls=@('Q' | docker --context desktop-linux exec -i $mdb openssl @probe 2>&1)
  $tlsExit=$LASTEXITCODE
  $lines=@(& dotnet $app preflight 2>&1)
  $code=$LASTEXITCODE
  if($phase -eq 'wrong'){
   # Only emit known trust errors, never raw connection diagnostics.
   $reason=[regex]::Match(($tls -join ' '),'verify error:num=(19:self[- ]signed certificate in certificate chain|20:unable to get local issuer certificate|21:unable to verify the first certificate)')
   if(!$tlsExit -or !$reason.Success -or $code -ne 1 -or $lines.Count -ne 1 -or
      $lines[0] -cnotmatch '^AuthenticationException\s'){
    throw "Expected TLS certificate rejection (preflight=$code TLS=$tlsExit)"
   }
   Write-Host "Formal wrong CA rejected VerifyFull preflight=$code AuthenticationException $($reason.Value) PASS"
   return
  }
  $plans=@($lines -cmatch '^Plan nd_\w+/\w+ (Compatible|Restricted) ')
  if($tlsExit -or !($tls -match 'Verification: OK') -or $code -or $plans.Count -ne 40 -or
     (Invoke-ProofSql $mdb "SELECT COUNT(*) FROM hw_main.int_nd_plan") -ne 40){throw "TLS preflight $phase (preflight=$code TLS=$tlsExit plans=$($plans.Count))"}
  if($phase -eq 'baseline'){$plans}
  Write-Host "Formal TLS VerifyFull 40 preflight PASS phase=$phase verification=OK"
 }
 Confirm-ProofTrust baseline
 try{
  [Environment]::SetEnvironmentVariable($ref,"$dir/source.pem")
  Confirm-ProofTrust wrong
 }finally{[Environment]::SetEnvironmentVariable($ref,$trusted)}
 Confirm-ProofTrust restored
 & dotnet $app tick
 if($LASTEXITCODE){throw 'Tick'}
 Write-Host 'Formal empty queue tick PASS'
 . "$PSScriptRoot/FormalFlow.ps1"
 & dotnet $app init 2>$null
 if(!$LASTEXITCODE){throw 'Bootstrap enabled'}
 Write-Host 'Formal bootstrap rejected'
 $env:HWJY_PROFILE_SHA256='0'*64
 & dotnet $app tick 2>$null
 if(!$LASTEXITCODE){throw 'Unapproved file accepted'}
 Write-Host 'Formal invalid digest rejected'
 if($browserFailed){throw 'Browser incomplete'}
}finally{
 if($servers.source.id -and (docker --context desktop-linux inspect -f '{{index .Config.Labels "hwjy.formal-proof"}}/{{.State.Paused}}' $servers.source.id 2>$null) -ceq "$tag/true"){
  $null=docker --context desktop-linux unpause $servers.source.id
 }
 if($servers.ods.id -and (docker --context desktop-linux inspect -f '{{index .Config.Labels "hwjy.formal-proof"}}/{{.State.Paused}}' $servers.ods.id 2>$null) -ceq "$tag/true"){
  $null=docker --context desktop-linux unpause $servers.ods.id
 }
 if($agentProcess -and !$agentProcess.HasExited){
  New-Item "$socket.stop" -ItemType File -ErrorAction SilentlyContinue|Out-Null
  $null=$agentProcess.WaitForExit(12000)
 }
 foreach($proc in @($apiProcess,$workerProcess,$agentProcess,$webProcess)){
  if($proc -and !$proc.HasExited){$proc.Kill($true);$proc.WaitForExit()}
 }
 $closingFailed=$false
 foreach($item in $servers.Values){
  if($item.id -match '^[a-f0-9]{64}$' -and (docker --context desktop-linux inspect -f '{{index .Config.Labels "hwjy.formal-proof"}}' $item.id 2>$null) -eq $tag){
   docker --context desktop-linux inspect $item.id --format '{{.Id}} {{json .Mounts}} {{json .HostConfig.Tmpfs}}' >> "$dir/closing.txt"
   if($LASTEXITCODE){$closingFailed=$true}
   $null=docker --context desktop-linux stop -t 90 $item.id
   if($LASTEXITCODE){$closingFailed=$true}
   if(docker --context desktop-linux ps -aq --no-trunc --filter "id=$($item.id)"){Write-Warning "Residual $($item.id)"}
  }
 }
 $env:MYSQL_ROOT_PASSWORD=$null
 $env:MYSQL_PWD=$null
}
if($closingFailed){throw 'Incomplete shutdown evidence'}
exit 0
