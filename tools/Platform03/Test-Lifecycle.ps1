param([Parameter(Mandatory)]$Evidence)
$ErrorActionPreference='Stop'
$Run='RunTest'
$Module='All'
$base=Join-Path ([IO.Path]::GetTempPath()) ('lifecycle-'+[guid]::NewGuid().ToString('N'))
$session="$base/Sessions"
New-Item -ItemType Directory $session|Out-Null
$childScript="$base/worker.cjs"
"const fs=require('fs'),net=require('net');net.createServer().listen(0,'127.0.0.1',function(){fs.writeFileSync(process.argv[2],String(this.address().port))})"|Set-Content $childScript
$children=@{}
$stops=[Collections.Generic.List[int]]::new()
function New-TestWorker([int]$id){
    $marker="$base/$([guid]::NewGuid().ToString('N'))"
    $p=Start-Process node -ArgumentList ('"'+$childScript+'"'),('"'+$marker+'"') -PassThru -WindowStyle Hidden
    $children[$id]=$p
    for($i=0;$i -lt 120 -and !(Test-Path $marker);$i++){Start-Sleep -Milliseconds 50}
    if($p.HasExited -or !(Test-Path $marker)){throw 'No listener'}
    $port=[int](Get-Content $marker)
    if($port -notin [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port){throw 'Missing child socket'}
    if($id -eq 99){$script:foreignPort=$port}
    "$id $($p.Id) $($p.StartTime.Ticks) $port"|Add-Content "$Evidence/children.log"
}
function Get-StartSnapshot([int]$id){
    $active=$children.ContainsKey($id)
    @{module=$id;container="role$id";file="module$id";image='node';volume="dir$id"
      status=$(if($active){'running'}else{'exited'});busy=@(if($id -eq 3 -and $case -eq 'foreign'){$script:foreignPort});phase='snapshot'}
}
function Invoke-Local([int]$id,$step){
    if($step -eq 'Stop'){
        if($case -eq 'stopfail' -and $id -eq 3){throw 'injected stop failure'}
        foreach($part in (100+$id),$id){
            $p=$children[$part]
            if($p -and !$p.HasExited){Stop-Process -InputObject $p;if(!$p.WaitForExit(3000)){throw 'child alive'}}
            $children.Remove($part)
        }
        $stops.Add($id)
    }elseif($step -eq 'Start'){
        if($case -eq 'pre'){throw 'preflight'}
        . $registration
        New-TestWorker $id
        if($case -in 'web','db-api'){New-TestWorker (100+$id)}
        if($id -eq $fail){
            if($case -eq 'timeout' -and $children[$id].WaitForExit(300)){throw 'worker exited early'}
            throw 'injected after creation'
        }
    }elseif(!$children.ContainsKey($id) -or $children[$id].HasExited){throw 'not ready'}
}
function Invoke-Case($actionName,[bool]$expectedFailure){
    $Action=$actionName
    $failed=$false
    try{Invoke-ManagedModules}catch{$failed=$true; $_.Exception.Message|Add-Content "$Evidence/scenarios.log"}
    if($failed -ne $expectedFailure){throw "Unexpected $case $actionName failed=$failed"}
}
try{
 foreach($version in 'r1','v2'){
    $scriptText=Get-Content "$PSScriptRoot/../a01-install-$version/Manage.ps1" -Raw
    foreach($fn in 'Save-StartRecord','Stop-Enlisted','Invoke-ManagedModules'){
        $start=$scriptText.IndexOf("function $fn(")
        if($start -lt 0){$start=$scriptText.IndexOf("function $fn {")}
        $end=$scriptText.IndexOf('function ',$start+10)
        . ([scriptblock]::Create($scriptText.Substring($start,$end-$start)))
    }
    if($scriptText.IndexOf('$started.Add($id)') -gt $scriptText.IndexOf('$proc=Start-Process') -or !$scriptText.Contains('$started.Add($id)')){throw 'registration order'}
    $offset=$scriptText.IndexOf('  $fresh=Get-StartSnapshot $id')
    $registration=[scriptblock]::Create($scriptText.Substring($offset,$scriptText.IndexOf('$started.Add($id)',$offset)+17-$offset))
    foreach($case in 'pre','created','timeout','middle','last','db-api','web','existing','foreign','stopfail','repeat','interrupt'){
        $fail=switch($case){'middle'{4}'last'{6}'stopfail'{4}'existing'{4}'foreign'{0}'pre'{0}'repeat'{0}'interrupt'{0}default{5}}
        $stops.Clear()
        if($case -eq 'existing'){New-TestWorker 5;$prior=$children[5].Id}
        if($case -eq 'foreign'){New-TestWorker 99}
        Invoke-Case Start ($case -notin 'repeat','interrupt')
        $order=switch($case){'middle'{'4,3,5'}'last'{'6,4,3,5'}'existing'{'4,3'}'stopfail'{'4,5'}'pre'{''}'repeat'{''}'interrupt'{''}default{'5'}}
        if($fail -gt 0 -and !(Get-Content "$Evidence/children.log" -Tail 1)){throw 'No real worker'}
        if(($stops -join ',') -ne $order){throw "$case wrong reverse order $stops"}
        if($case -eq 'foreign'){if($children[99].HasExited){throw 'foreign stopped'};Invoke-Local 99 Stop}
        if($case -eq 'existing'){if($children[5].Id -ne $prior){throw 'existing replaced'};Invoke-Local 5 Stop}
        if($case -eq 'repeat'){Invoke-Case Start $false;Invoke-Case Stop $false;Invoke-Case Stop $false}
        if($case -eq 'interrupt'){
            $record=Get-StartSnapshot 6;$record.phase='starting';Save-StartRecord $record
            Invoke-Case Start $true;Invoke-Case Stop $false
        }
        if($case -eq 'stopfail'){
            if((Get-Content "$session/$Run-T3.json" -Raw|ConvertFrom-Json).phase -ne 'pending'){throw 'no pending state'}
            $case='retry';Invoke-Case Stop $false;$case='stopfail'
        }
        if($children.Count){throw "Leaked process $case"}
        "PASS $version $case order=$order"|Tee-Object -Append "$Evidence/cases.txt"
    }
 }
}finally{
    foreach($p in $children.Values){if(!$p.HasExited){Stop-Process -InputObject $p}}
    Copy-Item "$session/*.jsonl" $Evidence
}
