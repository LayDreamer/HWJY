#requires -Version 7.5
param([switch]$Verify)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/../environment/paths.ps1"
Push-Location "$PSScriptRoot/../.."
$control=@{}
try {
    $layout=Get-Layout $PWD.Path
    if($env:ADMINCORE_ACCEPTANCE_INSTANCE_STATE){throw '禁止嵌套实例'}
    if($env:ADMINCORE_CONFIGCENTER_PATH -or $env:DbConfig__ConnectionString -or $env:DbConfig__Dbs__0__ConnectionString){
        throw '请在无外部开发覆盖的独立终端使用'
    }
    $dir=Join-Path $layout.Temp ('session-'+[guid]::NewGuid().ToString('N'))
    & ./tools/ci-mysql.ps1 -Action Start -WorkingDirectory $dir -Control $control
    try{
        if($Verify){
            Invoke-Checked pwsh @('-NoProfile','-File','tools/testing/test-services.ps1')
        }else{
            Write-Host '隔离空库会话。请先 build。用 tools/hwjy.ps1 start 和 stop，退出前停止所有本次服务。exit 结束。'
            & pwsh -NoProfile
            if($LASTEXITCODE){throw "会话异常退出 $LASTEXITCODE"}
        }
    }finally{
        & ./tools/ci-mysql.ps1 -Action Stop -WorkingDirectory $dir -Control $control
    }
}finally{Pop-Location}
