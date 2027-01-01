# 汉武数智运营平台数据库

从仓库根目录运行 `pwsh -NoProfile -File tools/database.ps1`。首次使用先读[初始化、升级与恢复](OPERATIONS.md)，开发改动按[增量规范](DEVELOPMENT.md)执行。旧路径见[逐文件对照表](PATHS.md)。数据库工具不随 Host 或 Worker 启动。

## 选择环境

同一实例上的每个库有自己的 `p0_schema_migration`。正式发布白名单仍是 `mysql/manifest.json` 中原有两项，表示单库基础结构。开发主库包含用户、组织、权限与分类，日志库单独承载登录和操作记录。采集中心主库与落地库分别管理。应用账号、迁移账号及采集侧账号各有边界。外部源系统不在本工具管理范围内。

执行 `pwsh -File tools/database.ps1 list` 查看来源、顺序和版本。下表是本机 Windows 验收实例的目标，不会把既有环境重定向到这些名称。实验须显式指定 `-AllowExperiment`。同名主库的不同实验应各用新实例，绝不串联安装。

|Profile|隔离库|用途及依赖|
|---|---|---|
|platform|admincore_acceptance|原始单库 P0，含日志表，仅验证基础结构|
|main|admincore_host|分库开发主库及分类，复用 LocalSeed|
|log|admincore_log|独立日志库。既有部署使用的 admincore_host_log 继续遵循自身安装器|
|catalog|admincore_host|商品目录试验，在开发主库 .003 后增加 .301，专用停写回退|
|messaging|hwjy_g2_test|收发件箱，独立验证可靠消息|
|traceability|ct_main|码、案件、事件及处理回执|
|units|hwjy_a04_main|商品单位审核、换算、范围与审计|
|inventory|admincore_host|盘点任务、来源快照、明细、历史及回执|
|channel|admincore_host|已登记的消息、盘点及渠道合成链，需渠道试验开关|
|design|hwjy_m02_main|活动设计、版本、授权及回执|
|collection|hwjy_g1_main|开发主库基线后应用采集主库链，含治理、映射及策略|
|ods|hwjy_g1_capture|独立落地库、检查点和存储过程，不连接源端|

`platform` 不可用来分别填充主、日志两库。以上为数据库层能力。正式业务安装、跨组共库、客户源接入、应用账号授权和角色分配仍需单独审批。

## 目录与业务边界

```text
database/
  README.md、AGENTS.md、DEVELOPMENT.md、OPERATIONS.md、PATHS.md
  i01-*.json                 已固定原始字节的独立联验清单
  platform02.json            专用平台菜单步骤
  maintenance/               人工菜单维护及其回退
    sqlite/                  历史 SQLite 清理及凭据说明
  mysql/
    manifest.json            默认基础白名单
    bootstrap/、baseline/    迁移历史基础设施、Admin.Core 结构
    dev/                     固定安装输入，主库、日志、分类和目录
    *-main.json、dev-log.json 固定或历史单库清单
    manifests/history.json   原路径到现路径及 SHA-256，非执行清单
    experiments/             业务候选及专用演练，见下表
    rollback/                原基础回退与新增退回脚本
    templates/               增量模板
```

新增时才创建 `migrations/<模块>/<profile>`、`verification/<模块>/<profile>` 和 `manifests/<profile>`。实验增量只进 `experiments/additions`。历史清单内的相对路径保留原文，通过精确映射解析。旧版同目录 up/down/check 及阶段清单成组保留。独立种子由 `tools/Hwjy.Init/LocalSeed.cs` 及 Host 的 Admin 种子资源提供，不重复生成种子 SQL。

|experiments 下业务目录|范围与专用入口|
|---|---|
|product/units、product/adoption|单位审核、商品映射与采用。.951 要求目录与消息均已成立，.952 依赖 .951，专用 tools/ndproduct|
|collection/access、connectors、scheduler|采集接入及合成源样例、分段采集、周期调度。历史主库与 ODS 阶段清单仅用于对应前缀|
|governance/mapping|数据范围、规则审核与事实映射，依赖采集主表|
|channel、channel/orders|渠道主数据、订单退货，订单依赖 .701 和专用试验开关|
|inventory、traceability|盘点和追溯分库。追溯旧候选 .403 与单位审核同号异义，联验走 .303|
|marketing/design、participation、campaign|活动设计、参与唯一约束、V2.10 活动与菜单。.704 仅用于 hwjy_i01，.705 仅限独立目录试验|
|membership|会员、参与、奖励和权益，要求设计与消息结构，外部依赖不自动拼装|
|integration、platform|跨模块绑定、采用、职责和平台菜单。按各自试验库和专用安装顺序执行|
|messaging|Outbox / Inbox 可靠消息，禁止跨库借用账本|

## 常用入口

```powershell
pwsh -File tools/database.ps1 help
pwsh -File tools/database.ps1 list
pwsh -File tools/database.ps1 validate
```

在[手册](OPERATIONS.md)的隔离会话中使用 `status → plan → init 或 upgrade → verify`。退回先 `plan -Version` 再 `rollback`，已退回版本仅用 `recover` 恢复。新增通过 `new` 生成。未知历史先只读核对，摘要失败保留原件，非空库拒绝初始化，锁冲突先检查其他会话，禁止抢锁。
