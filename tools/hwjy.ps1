#requires -Version 7.5
[CmdletBinding()]
param(
    [ValidateSet('help','doctor','status','start','stop','restart','build','test','check','clean','database')]
    [Parameter(Position=0)][string]$Command='help',
    [Parameter(Position=1)][string]$Action,
    [string]$Profile,[string]$Database,[string]$Version,[string]$Module,[string]$Name,[string]$Task,
    [switch]$ConfirmWrite,[switch]$AllowExperiment,[string]$BaselineSha,[switch]$Integration,
    [ValidateSet('All','Api','Worker','Frontend','Tools')][string]$Target='All',
    [ValidateSet('Local','Backend','Frontend','Full','Database','Integration','Browser','Special')][string]$Mode='Local',
    [string]$RuntimeRoot,[string]$Base,[switch]$WhatIf,[switch]$ConfirmClean,[string[]]$DatabaseArgs
)
$ErrorActionPreference='Stop'
$dbKeys='Profile','Database','Version','Module','Name','Task','ConfirmWrite','AllowExperiment','BaselineSha','Integration'
$bound=$PSBoundParameters
if($Command -ne 'database' -and ($Action -or $DatabaseArgs -or ($dbKeys | Where-Object { $bound.ContainsKey($_) }))){throw '数据库参数只用于 database'}
if($Command -eq 'help'){
    Get-Content "$PSScriptRoot/help.txt"
    return
}
. "$PSScriptRoot/environment/paths.ps1"
. "$PSScriptRoot/development/services.ps1"
. "$PSScriptRoot/testing/suites.ps1"
$previous=@{TEMP=$env:TEMP;TMP=$env:TMP;HWJYSigningRoot=$env:HWJYSigningRoot}
Push-Location (Split-Path $PSScriptRoot -Parent)
try{
    $layout=Get-Layout $PWD.Path $RuntimeRoot
    $ports=Read-Profile $layout
    if(!$env:HWJYSigningRoot){$env:HWJYSigningRoot=Join-Path $layout.Runtime 'DevSigning'}
    if($WhatIf -and $Command -ne 'clean'){throw '仅 clean 支持预览'}
    if($Command -in 'build','test','start','restart'){
        $null=New-Item -ItemType Directory -Force -Path $layout.Temp
        $env:TEMP=$env:TMP=$layout.Temp
    }
    switch($Command){
        'doctor' { Show-Environment $layout $ports -Doctor }
        'status' { Show-Environment $layout $ports }
        {$_ -in 'start','stop','restart'} {
            if($Target -eq 'Tools'){throw 'Tools 仅可构建'}
            Invoke-Services $layout $ports $Target $Command
        }
        'build' {
            Invoke-Checked python @('-B','tools/build/outputs.py','before')
            if($Target -ne 'Frontend'){
                $projects=if($Target -eq 'Tools'){
                    $entries=git ls-files 'tools/*.csproj'
                    if($LASTEXITCODE -or !$entries){throw '无法列举工具工程'}
                    $entries
                }elseif($Target -eq 'All'){'src/ZhonTai.sln'}else{'src/modules/admin/ZhonTai.Admin.Host'}
                foreach($project in $projects){Invoke-Checked dotnet @('build',$project,'-c','Release','-m:1','-nodeReuse:false','--tl:off')}
            }
            if($Target -in 'All','Frontend'){
                Push-Location $layout.Ui
                try{Invoke-Checked pnpm @('run','build')}finally{Pop-Location}
            }
            Invoke-Checked python @('-B','tools/build/outputs.py','record')
        }
        'check' {
            $a=@('-B','tools/quality/engineering.py')
            if($Base){$a+=@('--base',$Base,'--integration')}
            Invoke-Checked python $a
        }
        'test' { Invoke-Suites $layout $Mode }
        'clean' {
            $action=if($ConfirmClean -and !$WhatIf){'remove'}else{'preview'}
            if($action -eq 'remove'){
                foreach($service in 'Api','Worker','Frontend'){
                    if(Get-ManagedProcess $layout $service){throw '请先停止本树服务'}
                }
            }
            Invoke-Checked python @('-B','tools/build/outputs.py',$action)
        }
        'database' {
            foreach($key in $bound.Keys){
                if($key -notin ($dbKeys+@('Command','Action','DatabaseArgs'))){throw "database 不支持 $key"}
            }
            $entry=Join-Path $PSScriptRoot 'database.ps1'
            if(!(Test-Path -LiteralPath $entry)){throw '本树缺少数据库入口'}
            Assert-PlainPath $entry
            $forward=@()
            if($Action){$forward+=$Action}
            foreach($key in $dbKeys){
                if(!$bound.ContainsKey($key)){continue}
                $value=$bound[$key]
                if($value -is [switch]){
                    if($value.IsPresent){$forward+="-$key"}
                }else{
                    if(!$value -or $value.StartsWith('-')){throw "无效参数 $key"}
                    $forward+=@("-$key",$value)
                }
            }
            if($DatabaseArgs){
                if($forward.Count){throw '不可混用 DatabaseArgs 与具名参数'}
                $forward=$DatabaseArgs
            }
            Invoke-Checked pwsh (@('-NoProfile','-File',$entry)+$forward)
        }
    }
}catch{
    [Console]::Error.WriteLine("HWJY $Command 失败。"+$_.Exception.Message)
    exit 1
}finally{
    foreach($key in $previous.Keys){[Environment]::SetEnvironmentVariable($key,$previous[$key],'Process')}
    Pop-Location
}
