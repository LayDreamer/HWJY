#requires -Version 7.4
[CmdletBinding()]
param(
  [Parameter(Mandatory)][string]$Root,
  [Parameter(Mandatory)][ValidateSet('Install','Start','Check','Stop')][string]$Action
)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
if(![IO.Path]::IsPathFullyQualified($Root) -or $env:DOCKER_HOST -or $env:HWJY_I01_SAMPLE -or $env:HWJY_FORMAL_PROFILE -or $env:HWJY_G1_LOCAL -or $env:ADMINCORE_ENABLE_P0_ACCEPTANCE_FIXTURES -or
 (@($env:ASPNETCORE_ENVIRONMENT,$env:DOTNET_ENVIRONMENT) | Where-Object {$_ -and $_ -ne 'Development'})){throw 'Requires absolute path and local development environment only'}
$Root=(Get-Item -LiteralPath $Root).FullName.TrimEnd('\')
$src=Join-Path $Root 'Source'
$run=Split-Path $Root -Leaf
if($run -cnotin @('T3','T4') -or $Root -notlike "$PSScriptRoot\*" -or !(Test-Path -LiteralPath "$src/src/ZhonTai.sln") -or (Test-Path -LiteralPath "$src/.git")){throw 'Use an isolated T3 or T4 export below I01'}
for($dir=Get-Item -LiteralPath $src; $dir.FullName -ne $PSScriptRoot; $dir=$dir.Parent){
 if(!$dir -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) -or (Test-Path -LiteralPath "$($dir.FullName)/.git")){throw 'No repository or linked trial path allowed'}
}
$ct=$run -eq 'T3'
$tool=if($ct){'tools/CodeTrace'}else{'tools/a04-lab'}
$lab=if($ct){"$Root/Lab"}else{"$Root/private"}
$state=if($ct){"$lab/proof.json"}else{"$lab/state.json"}
if((Test-Path $lab) -and ((Get-Item -LiteralPath $lab).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Lab path redirected'}
if(!$ct -and (Get-FileHash -LiteralPath "$Root/baseline.json").Hash -ne '405EE91C9AA7CFF09E408113F97DFF3CAD07038F825D26BED04BC783F9C23325'){throw 'A04 baseline differs'}
if((Get-FileHash -LiteralPath "$PSScriptRoot/Unified.json").Hash -ne '83E69B3010E55260A964153231F08E4A0D2A4CC4FD01977DCD5E86BC31EBF55B'){throw 'Unexpected unified inventory'}
if((docker context show) -ne 'desktop-linux' -or (docker context inspect desktop-linux --format '{{.Endpoints.docker.Host}}') -ne 'npipe:////./pipe/dockerDesktopLinuxEngine'){throw 'Expected local desktop-linux pipe'}
$env:DOTNET_PROCESSOR_COUNT=3
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:MSBUILDDISABLENODEREUSE='1'
$session="$Root/local34/$Action-$(Get-Date -Format yyyyMMdd-HHmmssfff)-$PID"
function Invoke-LocalStep([string]$Label,[string[]]$Command){
  $file="$session/$Label-$(Get-Date -Format HHmmssfff).log"
  $exe=$Command[0]
  $params=$Command[1..($Command.Count-1)]
  if($exe -eq 'pwsh'){
    $proc=Start-Process -FilePath pwsh -WorkingDirectory $src -ArgumentList $params -PassThru -WindowStyle Hidden -RedirectStandardOutput $file -RedirectStandardError "$file.err"
    $proc.WaitForExit()
    $code=$proc.ExitCode
  }else{
    $PSNativeCommandUseErrorActionPreference=$false
    & $exe @params *> $file
    $code=$LASTEXITCODE
  }
  if($code){throw "Local $run $Label failed ($code). See restricted local logs in $session"}
  Write-Output "$run $Label OK"
}
function Invoke-LocalLab([string]$Name){Invoke-LocalStep $Name @('pwsh','-NoProfile','-File',"$tool/Lab.ps1",'-Action',$Name)}
function Get-LocalTrial {
  $p=Get-Content -LiteralPath $state -Raw | ConvertFrom-Json
  if($p.id -cnotmatch '^[a-f0-9]{64}$' -or $p.port -lt 36000 -or $p.port -gt 65535){throw 'Invalid trial record'}
  $m=(docker inspect --type container $p.id | ConvertFrom-Json)[0]
  if($m.Id -ne $p.id){throw 'Container mismatch'}
  if($ct){
    if($p.project -cnotmatch '^ct[a-f0-9]{32}$' -or $m.Config.Labels.'com.docker.compose.project' -ne $p.project -or $m.Config.Labels.'com.docker.compose.service' -ne 'db' -or $m.Config.Image -ne $p.image){throw 'T3 ownership failed'}
    $ports=@($p.api,($p.api+1),$p.web)
    $vol=$p.volume
  }else{
    if($p.name -cnotmatch '^a04d03-[a-f0-9]{14}$' -or $m.Config.Labels.'hwjy.a04' -ne $p.name -or $m.Image -ne $p.image){throw 'T4 ownership failed'}
    $ports=@($p.apiPort,$p.grpcPort,$p.webPort)
    $vol=$p.name
  }
  if(($m.Mounts|Where-Object Destination -eq '/var/lib/mysql').Name -ne $vol -or ($ports | Where-Object {$_ -lt 36000 -or $_ -gt 65535}) -or @((@($ports)+@($p.port))|Sort-Object -Unique).Count -ne 4){throw 'Local trial volume or ports changed'}
  [pscustomobject]@{record=$p;status=$m.State.Status;exitCode=$m.State.ExitCode;oom=$m.State.OOMKilled;ports=$ports}
}
function Assert-LocalPortsFree($Trial,[switch]$IncludeDb){
 $used=[Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port
 $ports=$Trial.ports
 if($IncludeDb){$ports+=@($Trial.record.port)}
 if($ports | Where-Object {$_ -in $used}){throw 'Expected dedicated ports to be idle'}
}
function Complete-LocalCtRecord($Trial){
  # Process.Path may not be available on the very first tick after Start-Process.
  # A non-empty recorded path is immutable. A missing one requires independent proof.
  if(!$ct){return}
  foreach($role in 'api','web'){
    $file="$lab/$role.pid"
    if(!(Test-Path -LiteralPath $file)){continue}
    $original=Get-Content -Raw -LiteralPath $file
    $meta=$original|ConvertFrom-Json
    if($null -ne $meta.exe){continue}
    $proc=Get-Process -Id $meta.pid -ErrorAction SilentlyContinue
    if(!$proc){continue}
    $application=if($role -eq 'api'){'dotnet.exe'}else{'node.exe'}
    $expected=(Get-Command -CommandType Application $application|Select-Object -First 1).Source
    $port=if($role -eq 'api'){$Trial.ports[0]}else{$Trial.ports[2]}
    $pattern=if($role -eq 'api'){'\sZhonTai\.Admin\.Host\.dll\s*$'}else{"\snode_modules/vite/bin/vite.js --host 127.0.0.1 --port $port --strictPort\s*$"}
    $path=if($role -eq 'api'){'health/ready'}else{'env.config.js'}
    $owner=Get-CimInstance -ClassName Win32_Process -Filter "ProcessId=$($proc.Id)"
    $listeners=@(Get-NetTCPConnection -OwningProcess $proc.Id -State Listen)
    if(!$expected -or $proc.Path -ne $expected -or $meta.port -ne $port -or
       $owner.ExecutablePath -ne $expected -or $owner.CommandLine -notmatch $pattern -or
       $proc.StartTime.ToUniversalTime().Ticks.ToString() -cne $meta.start -or !($port -in $listeners.LocalPort) -or
       ($listeners|Where-Object {$_.LocalAddress -ne '127.0.0.1' -or $_.LocalPort -notin $Trial.ports})){throw 'Could not corroborate missing process path'}
    if((Invoke-WebRequest -NoProxy -TimeoutSec 5 "http://127.0.0.1:$port/$path").StatusCode -ne 200 -or
       $proc.HasExited -or (Get-Content -Raw -LiteralPath $file) -cne $original){throw 'Ownership changed before completing path'}
    Copy-Item -LiteralPath $file -Destination "$session/$role.original.pid"
    $meta.exe=$expected
    $meta|ConvertTo-Json|Set-Content -LiteralPath $file -Encoding utf8NoBOM
    Write-Output "$run $role missing launch path independently corroborated"
  }
}
function Confirm-LocalCheck {
  $t=Get-LocalTrial
  if($t.status -ne 'running'){throw 'Trial is stopped'}
  if($ct){Invoke-LocalLab Verify}else{Invoke-LocalLab Check}
  Complete-LocalCtRecord $t
  foreach($role in 'api','web'){
    $file=if($ct){"$lab/$role.pid"}else{"$lab/$role.json"}
    $meta=Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $proc=Get-Process -Id $meta.pid
    $port=if($role -eq 'api'){$t.ports[0]}else{$t.ports[2]}
    if($proc.StartTime.ToUniversalTime().Ticks.ToString() -ne $meta.start -or
      ($ct -and ($meta.port -ne $port -or $meta.exe -ne $proc.Path)) -or (!$ct -and $meta.name -ne $t.record.name)){throw 'Process owner changed'}
    $listeners=@(Get-NetTCPConnection -State Listen -OwningProcess $proc.Id)
    if(!($port -in $listeners.LocalPort) -or ($listeners|Where-Object {$_.LocalAddress -ne '127.0.0.1' -or $_.LocalPort -notin $t.ports})){throw 'Loopback owner or listener mismatch'}
  }
  $url="http://127.0.0.1:$($t.ports[0])"
  $web="http://127.0.0.1:$($t.ports[2])"
  if((Invoke-WebRequest -NoProxy -TimeoutSec 10 "$url/health/ready").StatusCode -ne 200 -or !(Invoke-WebRequest -NoProxy -TimeoutSec 10 "$web/env.config.js").Content.Contains($url)){throw 'Health or web config mismatch'}
  $spec=Invoke-RestMethod -NoProxy -TimeoutSec 10 "$url/doc/admin/swagger/admin/swagger.json"
  $routes=@($spec.paths.psobject.Properties.Name | Where-Object {$_ -match '/(code-trace|unit-review|stocktake|campaign-design)/'})
  $path=if($ct){'code-trace'}else{'unit-review'}
  $expected=if($ct){6}else{10}
  if($routes.Count -ne $expected -or ($routes | Where-Object {$_ -notlike "/api/admin/$path/*" -or !$spec.paths.$_.post})){throw 'Scope of enabled routes differs'}
  foreach($disabled in 'code-trace','unit-review','stocktake','campaign-design'){
    if($disabled -eq $path){continue}
    $verb=if($disabled -in @('code-trace','unit-review')){'POST'}else{'GET'}
    if((Invoke-WebRequest -NoProxy -TimeoutSec 10 -SkipHttpErrorCheck -Method $verb "$url/api/admin/$disabled/scope").StatusCode -ne 404){throw 'Disabled module was routable'}
  }
  Write-Output "$run READY Web=$web API=$url routes=$expected, 3 disabled scopes 404"
}
function Stop-LocalTrial {
  $t=Get-LocalTrial
  if($t.status -eq 'running'){
    if($ct){
      Complete-LocalCtRecord $t
      Invoke-LocalLab Stop
      Assert-LocalPortsFree $t
      Invoke-LocalStep StopDb @("pwsh","-NoProfile","-File","$PSScriptRoot/StopTrace.ps1")
    }else{
      if(Test-Path "$lab/web.json"){Invoke-LocalStep WebOff @('pwsh','-NoProfile','-File',"$tool/Web.ps1",'Stop')}
      Invoke-LocalLab StopHost
      Assert-LocalPortsFree $t
      Invoke-LocalLab Stop
    }
  }
  $end=Get-LocalTrial
  if($end.status -ne 'exited' -or $end.exitCode -ne 0 -or $end.oom){throw 'Expected clean database exit'}
  Assert-LocalPortsFree $end -IncludeDb
  Write-Output "$run stopped. Ports released, owned data retained."
}
Push-Location -LiteralPath $src
$lock=$null
try{
  $lock=[IO.File]::Open("$Root/local34.lock",'OpenOrCreate','ReadWrite','None')
  $null=New-Item -ItemType Directory -Path $session -Force
  $manifest=Get-Content -LiteralPath "$PSScriptRoot/Unified.json" -Raw|ConvertFrom-Json -AsHashtable
  foreach($name in $manifest.Keys){
    if($Action -eq 'Stop' -and $name -notmatch '^(tools/(CodeTrace|a04-lab)/|deploy/dev/)'){continue}
    $expected=$manifest[$name]
    if($Action -ne 'Install' -and $name -eq 'src/platform/ZhonTai.Plugin.Lazy.SlideCaptcha.Core/ZhonTai.Plugin.Lazy.SlideCaptcha.Core.xml'){
      # Release documentation generated by this frozen SDK build.
      $expected='E425F518821368950C13DF3649110030F2628CB3F4B5A2F2BC6C4563DD8E9D43'
    }
    $file="$src/$name"
    if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([IO.File]::ReadAllBytes($file))) -ne $expected){throw "Trial content drift in $name"}
  }
  switch($Action){
    Install {
      if((Test-Path "$Root/private") -or (Test-Path "$Root/Lab") -or (Test-Path "$src/ui/zhontai.ui.admin.vue3/node_modules")){throw 'Install on a fresh extraction only. Use Start for retained data.'}
      $common=@('-c','Release','-m:2','-nr:false','--tl:off','-p:NuGetAudit=false','--source',"$env:USERPROFILE/.nuget/packages")
      Invoke-LocalStep build (@('dotnet','build','src/ZhonTai.sln')+$common)
      if($ct){Invoke-LocalStep tool (@('dotnet','build',$tool)+$common)}
      Push-Location ui/zhontai.ui.admin.vue3
      try{Invoke-LocalStep pnpm @('pnpm.cmd','install','--offline','--frozen-lockfile','--package-import-method=copy')}finally{Pop-Location}
      if($ct){foreach($a in 'New','Init','Init','Empty','Verify'){Invoke-LocalLab $a}}
      else{foreach($a in 'Init','Install','Install','Check'){Invoke-LocalLab $a}}
      Stop-LocalTrial
    }
    Start {
      $t=Get-LocalTrial
      if($t.status -notin 'running','exited'){throw 'Unexpected container state'}
      Assert-LocalPortsFree $t -IncludeDb:($t.status -eq 'exited')
      if($ct){
        if($t.status -eq 'exited'){Invoke-LocalLab StartDb}
        Invoke-LocalLab Verify
        $privateDir="$lab/$($t.record.project)"
      }else{
        Invoke-LocalLab Resume
        Invoke-LocalLab Check
        $privateDir=$lab
      }
      # Preserve previous console evidence beside the originals. Never export local secrets.
      $prior="$privateDir/previous-$(Get-Date -Format yyyyMMdd-HHmmssfff)"
      $null=New-Item -ItemType Directory -Path $prior
      foreach($file in 'api.out','api.err','web.out','web.err','api.json','web.json'){
        if(Test-Path -LiteralPath "$privateDir/$file"){Copy-Item -LiteralPath "$privateDir/$file" -Destination $prior}
      }
      Invoke-LocalLab Start
      if(!$ct){Invoke-LocalStep WebOn @('pwsh','-NoProfile','-File',"$tool/Web.ps1",'Start')}
      Confirm-LocalCheck
    }
    Check { Confirm-LocalCheck }
    Stop { Stop-LocalTrial }
  }
}finally{
  if($lock){$lock.Dispose()}
  Pop-Location
}
