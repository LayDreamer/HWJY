# Run inside the heavy-test lock with an external, approved mock kit.
param([Parameter(Mandatory)]$Evidence,[Parameter(Mandatory)]$Kit,[string]$SecondSource=$PWD.Path)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
$first=$PWD.Path
$env:HWJY_G1_LAB_SLOT='r1'
$env:HWJY_G1_KIT=$Kit
$env:HWJY_G1_BROWSER='isolated-lab'
$before=@(docker ps -aq --no-trunc;docker network ls -q --no-trunc;docker volume ls -q)
$before|Set-Content "$Evidence/before.txt"
$prefix='p'+[guid]::NewGuid().ToString('N').Substring(0,7)
"disposable R1 synthetic only $prefix $first $SecondSource" > "$Evidence/plan.txt"
$owned=@{}
function Select-Side($side){
    Set-Location $(if($side -eq 'a'){$first}else{$SecondSource})
    $env:HWJYSigningRoot=[IO.Path]::GetFullPath("$PWD/../Runtime/DevSigning")
    $env:HWJY_G1_INSTANCE=$prefix+$side
    $env:HWJY_G1_ACCEPT_SLOT=if($side -eq 'b'){'parallel'}else{$null}
    . ./tools/g1/Instance.ps1
    $script:spec=Get-G1Instance $true
}
function Invoke-Side($side,$verb){
    Select-Side $side
    "$side $verb $(Get-Date -Format o)" |Tee-Object -Append "$Evidence/steps.log"
    $prefixLog="$Evidence/$side-$verb-$([guid]::NewGuid().ToString('N'))"
    # Wait only for the launcher, not for a pipe handle inherited by its long-running services.
    $launcher=Start-Process pwsh -WindowStyle Hidden -WorkingDirectory $PWD -PassThru -ArgumentList @(
        '-NoProfile','-File','tools/g1/Sandbox.ps1','-Action',$verb,'-EnableLocalMock'
    ) -RedirectStandardOutput "$prefixLog.out" -RedirectStandardError "$prefixLog.err"
    if(!$launcher.WaitForExit(420000)){throw 'Launcher timeout'}
    if($launcher.ExitCode){throw "Launcher failed $side $verb, inspect $prefixLog.err"}
}
function Test-Side($side,[switch]$Chrome){
    Select-Side $side
    $env:HWJY_G1_API_PORT=$spec.Api
    $env:HWJY_G1_WEB_PORT=$spec.Web
    $env:HWJY_G1_ROOT=$spec.Root
    $env:HWJY_G1_LOCAL='lab'
    foreach($url in "http://127.0.0.1:$($spec.Api)/health/ready","http://127.0.0.1:$($spec.Web)/env.config.js"){
        $reply=Invoke-WebRequest $url -TimeoutSec 10 -NoProxy -MaximumRedirection 0
        if($reply.StatusCode -ne 200 -or ($url.EndsWith('.js') -and !$reply.Content.Contains("127.0.0.1:$($spec.Api)"))){throw 'Endpoint mismatch'}
        "PASS $side $url"|Add-Content "$Evidence/steps.log"
    }
    if($Chrome){node tools/g1/browser.cjs --instance *>> "$Evidence/steps.log"}
    $env:HWJY_G1_LOCAL=$null
}
function Remove-Side($side){
    Select-Side $side
    $path="$($spec.Root)/lab/instances.json"
    if(!(Test-Path $path)){return}
    $x=Get-Content $path -Raw|ConvertFrom-Json -AsHashtable
    if($x.instance -cne $env:HWJY_G1_INSTANCE -or $x.root -ine $spec.Root -or $x.tag -cnotmatch '^[a-f0-9]{12}$' -or $x.network -in $before){throw 'unverified side'}
    $x|ConvertTo-Json -Depth 6 > "$Evidence/$side.json"
    $net=(docker network inspect $x.network|ConvertFrom-Json)[0]
    if($net.Labels.'hwjy.g102' -cne $x.tag -or $net.Id -cne $x.network){throw 'wrong network'}
    if($x.main.extended -and (docker inspect $x.main.id --format '{{.State.Running}}') -eq 'true'){Invoke-Side $side Stop}
    foreach($role in 'main','ods','source'){
        $entry=$x[$role]
        if(!$entry){continue}
        $id=$entry.id
        $ct=(docker inspect $id|ConvertFrom-Json)[0]
        $v=($ct.Mounts|Where-Object Destination -eq '/var/lib/mysql').Name
        if($ct.Id -cne $id -or $id -in $before -or $ct.Config.Labels.'hwjy.g102' -cne $x.tag -or
           $ct.Name -cne "/hwjy-g102-lab-$role-$($x.tag)" -or $ct.HostConfig.NetworkMode -cne $net.Name -or
           $v -in $before -or $v -cnotmatch '^[a-f0-9]{64}$' -or ($entry.volume -and $entry.volume -cne $v) -or
           @(docker ps -aq --no-trunc --filter "volume=$v") -join ',' -cne $id){throw 'side ownership'}
        if($ct.State.Running){docker stop --timeout 90 $id|Out-Null}
        if((docker inspect $id --format '{{.State.ExitCode}} {{.State.OOMKilled}}') -ne '0 false'){throw 'abnormal exit'}
        "$id $role $v exit=0 diff=$(@(docker diff $id).Count)"|Add-Content "$Evidence/retired.txt"
        docker container rm $id|Out-Null
        if(docker ps -aq --filter "volume=$v"){throw 'volume users'}
        docker volume rm $v|Out-Null
    }
    if((docker network inspect $net.Id --format '{{len .Containers}}') -ne '0'){throw 'network users'}
    docker network rm $net.Id|Out-Null
    $owned.Remove($side)
}
try {
    foreach($side in 'a','b'){
        Select-Side $side
        if(Test-Path $spec.Root){throw 'existing directory'}
        $owned[$side]=$true
        Invoke-Side $side Init
    }
    Invoke-Side a Start
    Test-Side a
    Select-Side b
    $busy=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,$spec.Api)
    $busy.Start()
    try {
        $rejected=$false
        try{Invoke-Side b Start}catch{$rejected=$true}
        if(!$rejected -or !$busy.Server.IsBound){throw 'conflict handling'}
        Test-Side a
        'PASS conflict refused, a healthy'|Add-Content "$Evidence/steps.log"
    }finally{$busy.Stop()}
    Invoke-Side b Start
    Invoke-Side a Start
    Test-Side a -Chrome
    Test-Side b -Chrome
    Invoke-Side a Stop
    Test-Side b
    Invoke-Side a Start
    Test-Side a
    Test-Side b
    Remove-Side a
    Test-Side b -Chrome
    'PASS dual instance'|Add-Content "$Evidence/steps.log"
}finally{
    foreach($side in @($owned.Keys)){try{Remove-Side $side}catch{Write-Warning "$side cleanup pending $($_.Exception.Message)"}}
    Set-Location $first
    if($owned.Count){throw 'cleanup incomplete'}
}
