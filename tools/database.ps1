#requires -Version 7.5
param(
    [ValidateSet('help','list','validate','new','status','plan','init','upgrade','verify','rollback','recover')]
    [string]$Action='help',
    [string]$Profile, [string]$Database, [string]$Version,
    [string]$Module, [string]$Name, [string]$Task,
    [switch]$ConfirmWrite, [switch]$AllowExperiment,
    [ValidatePattern('^[0-9a-f]{40}$')][string]$BaselineSha, [switch]$Integration
)
$ErrorActionPreference='Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    if (($Integration -or $BaselineSha) -and $Action -ne 'validate') { throw '基线参数仅适用于 validate' }
    if ($Action -eq 'help') {
        Write-Output @"
数据库管理（PowerShell 7.5+ / Python 3.12+ / .NET 10）
离线 list 列出环境，validate 校验登记，new 创建增量三件套及清单。
整合检查使用 validate -Integration -BaselineSha <可信目标提交的完整 SHA>，GitHub Actions 按事件核对。
只读 status、plan、verify。写库 init、upgrade、rollback、recover 必须 -ConfirmWrite。
连接操作需 -Profile 与 -Database，实验另加 -AllowExperiment，回退/恢复需 -Version。
仅接受 ci-mysql.ps1 的隔离 33306 实例和进程内配置，详见 database/README.md。
pwsh -File tools/database.ps1 plan -Profile main -Database admincore_host
pwsh -File tools/database.ps1 new -Profile main -Module product -Version 20270101.001 -Name product_tag -Task HWJY-EXAMPLE
"@
        exit 0
    }
    if ($Action -in 'validate','list') {
        $options = @()
        if ($Integration) { $options += '--integration' }
        if ($BaselineSha) { $options += @('--baseline-sha', $BaselineSha) }
        & python -I tools/db/catalog.py $Action @options
        exit $LASTEXITCODE
    } elseif ($Action -eq 'new') {
        if (!$Profile -or !$Module -or !$Name -or !$Version -or !$Task) { throw '需要 Profile、Module、Name、Version、Task' }
        & python -I tools/db/catalog.py new $Profile $Module $Version $Name $Task
        exit $LASTEXITCODE
    } else {
        if (!$Profile -or !$Database) { throw '必须明确 Profile 和 Database' }
        $write = if ($ConfirmWrite) {'yes'} else {'no'}
        $trial = if ($AllowExperiment) {'yes'} else {'no'}
        $target = if ($Version) {$Version} else {'-'}
        & dotnet tools/AdminCore.P0.Release/bin/Release/net10.0/AdminCore.P0.Release.dll managed $Action $Profile $Database $target $write $trial
        exit $LASTEXITCODE
    }
} finally { Pop-Location }
