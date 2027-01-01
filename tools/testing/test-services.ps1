#requires -Version 7.5
$ErrorActionPreference='Stop'
. "$PSScriptRoot/../environment/paths.ps1"
. "$PSScriptRoot/../development/services.ps1"
$layout=Get-Layout $PWD.Path
$ports=Read-Profile $layout
Assert-Instance $layout
function Run-Command($Action,$Target='All',[switch]$Reject) {
    & pwsh -NoProfile -File tools/hwjy.ps1 $Action -Target $Target
    if(($LASTEXITCODE -ne 0) -ne [bool]$Reject){throw "意外结果 $Action $Target $LASTEXITCODE"}
}
foreach($s in 'Api','Worker','Frontend'){
    if(Get-ManagedProcess $layout $s){throw '已有运行中的服务，禁止复用'}
}
$listener=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,$ports.Frontend)
$listener.Start()
try{Run-Command start Frontend -Reject}finally{$listener.Stop()}
try{
    Run-Command start
    Run-Command start Api -Reject
    foreach($s in 'Api','Worker','Frontend'){
        if(!(Get-ManagedProcess $layout $s)){throw "$s 未持续运行"}
    }
    $origin="http://127.0.0.1:$($ports.Api)"
    $ready=Invoke-WebRequest "$origin/health/ready" -NoProxy -SkipHttpErrorCheck -TimeoutSec 10
    Write-Host "Api ready=$($ready.StatusCode)"
    if($ready.StatusCode -ne 200){throw 'API 未就绪'}
    $web=Invoke-WebRequest "http://127.0.0.1:$($ports.Frontend)/env.config.js" -NoProxy -TimeoutSec 5
    if(!$web.Content.Contains($origin)){throw '前端未绑定本轮 API'}
    Write-Host 'PASS isolated frontend API URL'
    $path="$($layout.State)/Frontend.json"
    $original=Get-Content $path -Raw
    try{
        foreach($field in 'root','ticks','marker'){
            $record=$original | ConvertFrom-Json
            $record.$field=if($field -eq 'ticks'){1}else{'foreign'}
            $record | ConvertTo-Json | Set-Content $path
            Run-Command stop Frontend -Reject
            if(!(Get-Process -Id $record.id)){throw '误停'}
        }
    }finally{$original | Set-Content $path}
    $p=Get-ManagedProcess $layout Frontend
    $p.Kill()
    $p.WaitForExit()
    Run-Command restart Frontend
    Run-Command restart Frontend
    Run-Command status
}finally{Run-Command stop}
foreach($s in 'Api','Worker','Frontend'){
    if(Get-ManagedProcess $layout $s){throw '进程残留'}
}
Write-Host 'Lifecycle PASS'
