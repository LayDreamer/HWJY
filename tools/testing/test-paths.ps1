#requires -Version 7.5
$ErrorActionPreference='Stop'
. "$PSScriptRoot/../environment/paths.ps1"
. "$PSScriptRoot/suites.ps1"
function Must-Reject([scriptblock]$Action){
    try{&$Action}catch{return}
    throw '负例未被拒绝'
}
$base=Get-Layout (Resolve-Path "$PSScriptRoot/../..").Path
$fixture=Join-Path $base.Temp ("工程 样例-"+[guid]::NewGuid().ToString('N'))
$previous=$env:HWJY_RUNTIME_ROOT
try{
    $env:HWJY_RUNTIME_ROOT=$null
    $root=Join-Path $fixture 'Source'
    $null=New-Item -ItemType Directory -Path "$root/src"
    $null=New-Item -ItemType File -Path "$root/src/ZhonTai.sln"
    Invoke-Checked git @('init','-q',$root)
    $local=Get-Layout $root
    if($local.Runtime -ne (Join-Path $fixture Runtime)){throw '普通仓库路径'}
    $env:HWJY_RUNTIME_ROOT="$fixture\Runtime-private"
    if((Get-Layout $root).Runtime -ne $env:HWJY_RUNTIME_ROOT){throw '环境变量覆盖'}
    if((Get-Layout $root $local.Runtime).Runtime -ne $local.Runtime){throw '显式参数优先'}
    Must-Reject { Get-Layout $root $base.Runtime }
    Must-Reject { Get-Layout $root '../Runtime' }
    Must-Reject { Get-Layout $root "$fixture\Runtime\..\Temp" }
    Must-Reject { Get-Layout $root (Join-Path $fixture Worktrees old Runtime) }
    Must-Reject { Get-Layout $fixture }
    $null=New-Item -ItemType Junction -Path $local.Runtime -Target $root
    try{Must-Reject { Get-Layout $root $local.Runtime }}finally{[IO.Directory]::Delete($local.Runtime)}
    $null=New-Item -ItemType Directory -Path $local.State
    Copy-Item "$PSScriptRoot/../environment/profile.example.json" "$($local.State)/profile.json"
    $config=Read-Profile $local
    if($config.Api -ne 28110){throw '模板无效'}
    '{}' | Set-Content "$($local.State)/profile.json"
    Must-Reject {Read-Profile $local}
    Must-Reject {Invoke-Checked pwsh @('-NoProfile','-Command','exit 7')}
    Must-Reject {Get-NodeTotals "# tests 0" }
    $sample=@('tests 1','pass 1','fail 0','cancelled 0','skipped 0','todo 0') -join [Environment]::NewLine
    $null=Get-NodeTotals $sample
    Must-Reject {Get-NodeTotals ($sample.Replace(' 1',' 0'))}
    Write-Host 'PASS paths, config, child exit and Node totals'
}finally{
    $env:HWJY_RUNTIME_ROOT=$previous
    Assert-PlainPath $fixture
    if((Split-Path $fixture -Parent) -eq $base.Temp -and (Split-Path $fixture -Leaf) -match '^工程 样例-[a-f0-9]{32}$'){
        foreach($item in Get-ChildItem -LiteralPath $fixture -Force -Recurse){Assert-PlainPath $item.FullName}
        [IO.Directory]::Delete($fixture,$true)
    }
}
