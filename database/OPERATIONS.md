# 初始化、升级、退回和异常恢复

## 适用范围与前置条件

以下命令从仓库根目录执行。用 PowerShell 7.5+、Python 3.12+、Git、.NET 10 和本机受控开发签名。CI 及开发者应先按根 README 设置 `HWJYSigningRoot`。每次修改后重建工具。离线校验不需要连接数据库或生成签名。

```powershell
pwsh -NoProfile -File tools/database.ps1 validate
if ($LASTEXITCODE) { throw '清单未通过' }
dotnet build tools/AdminCore.P0.Release -c Release
if ($LASTEXITCODE) { throw '构建失败' }
```

管理入口只接受本次进程经 `tools/ci-mysql.ps1` 证明的 Windows 临时实例，限定回环 33306、TLS Required、受控账号、UUID、端口、数据目录、进程路径与启动时间。旧部署及普通 3306 不在入口的写入范围。原 Host 启动参数、日志路由和自动同步开关保持独立。不要在生产或有真实数据的机器上照搬验收授权。

## 从零开始

在新 PowerShell 进程中运行下段。Windows 启动器在空目录开独立服务，已有监听或目录会拒绝。预置 `ADMINCORE_MYSQL_BIN` 可使用受信任的 8.4.11 bin 目录，未提供时由项目脚本下载。工作目录建议置于项目 Temp，按批次分开。将后续的升级、回退命令插在 try 内、停止之前。初始化执行平台种子时使用一次性随机凭据，仅为数据库验收，不输出该值。

```powershell
$ErrorActionPreference = 'Stop'
$control = @{}
$batch = [guid]::NewGuid().ToString('N')
$project = Split-Path (Split-Path (git rev-parse --path-format=absolute --git-common-dir))
$work = Join-Path $project "Temp/DB-REHEARSAL/db-$batch"
function Invoke-DatabaseStep {
    & pwsh -NoProfile -File tools/database.ps1 @args
    if ($LASTEXITCODE) { throw '停止，检查上一步' }
}
try {
    & ./tools/ci-mysql.ps1 -Action Start -WorkingDirectory $work -Control $control
    $env:HWJY_DB_SEED_PASSWORD = [guid]::NewGuid().ToString('N')
    $env:ADMINCORE_RELEASE_MYSQL = $env:ADMINCORE_HOST_MYSQL
    Invoke-DatabaseStep plan -Profile main -Database admincore_host
    Invoke-DatabaseStep init -Profile main -Database admincore_host -ConfirmWrite
    Invoke-DatabaseStep verify -Profile main -Database admincore_host
    $env:ADMINCORE_RELEASE_MYSQL = $env:ADMINCORE_HOST_MYSQL_LOG
    Invoke-DatabaseStep init -Profile log -Database admincore_log -ConfirmWrite
    Invoke-DatabaseStep verify -Profile log -Database admincore_log
} finally {
    $env:ADMINCORE_RELEASE_MYSQL = $null
    $env:HWJY_DB_SEED_PASSWORD = $null
    if ($control.Uuid) {
        & ./tools/ci-mysql.ps1 -Action Stop -WorkingDirectory $work -Control $control
    }
}
```

停止后保留停机证明，核对 PID 正常退出、端口释放、无挂载与硬链接后按本机规范回收本批临时文件。不要把该目录作为下一次 Start 的目标。基础发布验证在同一空实例的另一库使用下列命令。

```powershell
$env:ADMINCORE_RELEASE_MYSQL = $env:ADMINCORE_ACCEPTANCE_MYSQL
Invoke-DatabaseStep init -Profile platform -Database admincore_acceptance -ConfirmWrite
Invoke-DatabaseStep verify -Profile platform -Database admincore_acceptance
```

## 已有可信历史

下列示例针对隔离日志库。status、plan、verify 只读。upgrade 只执行完整成功前缀后的登记项。已有同名表、未知版本、跳号依赖、空历史、失败或摘要不符时不得认领。重复升级看到 `applied=` 为空表示未执行新版本。

```powershell
$env:ADMINCORE_RELEASE_MYSQL = $env:ADMINCORE_HOST_MYSQL_LOG
Invoke-DatabaseStep status -Profile log -Database admincore_log
Invoke-DatabaseStep plan -Profile log -Database admincore_log
Invoke-DatabaseStep upgrade -Profile log -Database admincore_log -ConfirmWrite
Invoke-DatabaseStep verify -Profile log -Database admincore_log
```

## 新增演练及回退

仅在专用测试分支和临时库演练。先按上节完成日志库初始化。演练会向工作区写入 4 个文件，不能作为业务迁移交付，跑完逐一核实并移除本次样例。以下命令应按顺序执行。

```powershell
Invoke-DatabaseStep new -Profile log -Module platform -Version 20270101.001 -Name audit_probe -Task DB-TEST
Invoke-DatabaseStep validate
Invoke-DatabaseStep plan -Profile log -Database admincore_log
Invoke-DatabaseStep upgrade -Profile log -Database admincore_log -ConfirmWrite
Invoke-DatabaseStep verify -Profile log -Database admincore_log
Invoke-DatabaseStep plan -Profile log -Database admincore_log -Version 20270101.001
Invoke-DatabaseStep rollback -Profile log -Database admincore_log -Version 20270101.001 -ConfirmWrite
Invoke-DatabaseStep recover -Profile log -Database admincore_log -Version 20270101.001 -ConfirmWrite
Invoke-DatabaseStep verify -Profile log -Database admincore_log
```

plan 显示后继、版本、脚本和允许条件。写入再次在 P0 锁内检查，自动回退仅对已登记的末版新表开放，持写锁检查为空后执行。表内有记录或存在后继时停止。MySQL DDL 可能隐式提交，事务无法保证恢复。回退成功留下 RolledBack，普通 upgrade 不会重放，recover 只重放已核准且已回退的同一版本。

|情形|处理|
|---|---|
|无持久影响的可逆操作|在专用流程验证并按原授权撤销，通用命令不推定安全|
|有条件回退|停写，备份，证明末版、无依赖、空表，复核 plan 后显式确认|
|已有库存、积分、资金、核销、奖励、权益、审计数据|保留流水，批准后通过前向补偿或冲销处理，禁止删账|
|Running、Failed 或部分 DDL|保全历史与日志，核对对象和摘要，在独立空库恢复匹配备份并验证后由负责人批准切换。无可靠备份时隔离现场，由 DBA 制定补偿方案|
|安装器限定或不可逆版本|禁止通用自动回退。目录 .301 需专用安装器、锁定写账号、停机证明和业务空值检查|

无可信历史时只允许只读盘点。status/plan 可报告未知对象数量和缺表。由 DBA 比对表列、约束、索引、菜单、种子与业务数据，模块负责人复核适用版本，恢复副本演练并签认接管方案。禁止填充历史或手工改为成功。

## 专用链和历史安装

实验按总导航选 profile，另需 `-AllowExperiment`。迁移身份分别为 catalog 的 hwjy_migrate、messaging 的 g2_migrate、traceability 的 ct_migrate、units 的 hwjy_a04_migrate、inventory 和 channel 的 a05_migrate、design 的 m02_migrate、collection 和 ods 的 g1_migrate。必须由隔离环境管理员按既有边界预配空库和专有授权，工具不提权。渠道需 `HWJY_CHANNEL_LAB=synthetic-v1`，ODS 需预置锁定的 g1_def 及存储过程相关授权。实验只适用于合成数据。其他候选走独立安装器。

原 CLI 的 preflight 保留原校验。旧 apply 写入还需 `--profile`、`--database`、`--mode init` 或 `--mode upgrade`、`--confirm`，只接受受控进程变量，拒绝命令行连接值。旧清单与当前登记必须完全一致。旧包按原版恢复。需要旧布局原件时，可在独立空目录导出固定 SQL 和清单，导出物禁止作为另一套维护源。

```powershell
$project = Split-Path (Split-Path (git rev-parse --path-format=absolute --git-common-dir))
$parent = New-Item -ItemType Directory -Path (Join-Path $project ("Temp/DB-EXPORT/" + [guid]::NewGuid().ToString('N')))
$dest = Join-Path $parent.FullName 'legacy'
pwsh -File tools/db/export-legacy.ps1 -Destination $dest
```

重新安装要重建与源码匹配的签名和清单，不能将新 SQL 混放到旧安装包。平台环境配置与密钥始终外置。旧专用安装器需要的固定端口和停写证明不由本工具替代。

## 选择可信历史基线

日常检查执行 `pwsh -NoProfile -File tools/database.ps1 validate`。在本地 Git 工作树中默认使用 HEAD 与本地 develop 的共同祖先，检查工作区及其后提交。无 Git 时只检查离线登记与文件，缺少 develop 或共同祖先等于 HEAD 时没有独立的跨提交证明。LOCAL 结果只用于开发。

分支整合时先核对目标分支及其完整 SHA。在包含该基线的候选树上执行下列命令。基线必须来自经过核实的目标，不能从候选自行选取较早的提交。目标已前移时重新核实并基于最新目标准备试合并树。

```powershell
$base = git rev-parse --verify refs/heads/develop
if ($LASTEXITCODE) { throw '无法确定目标基线' }
pwsh -NoProfile -File tools/database.ps1 validate -Integration -BaselineSha $base
if ($LASTEXITCODE) { throw '整合基线或历史检查失败' }
pwsh -NoProfile -File tools/run-quality-gate.ps1 -Mode Full -Integration -BaselineSha $base
if ($LASTEXITCODE) { throw '完整门禁失败' }
```

单独使用 `-BaselineSha` 可以在本地核对指定祖先。正式 `-Integration` 要求独立基线等于本地 develop 当前提交并具备真实祖先关系。基线缺失、对象不可读、仅有自身 HEAD 或候选未包含目标时停止。先补齐可信历史或准备正确的候选树，不能把失败改成本地通过。CI 来源见[质量门禁](../tools/QUALITY-GATE.md)。
