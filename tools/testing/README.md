# 测试覆盖与判定

在 Source 使用 `./tools/hwjy.ps1 test -Mode 名称`。Local 为日常双端，Backend 与 Frontend 分别运行对应 Local 范围。Database 与 Integration 调用 Full 的 Backend 范围，包含数据库及跨模块验收。Full 执行完整原门禁，另运行依赖审计。均需已还原依赖和后端签名。Windows MySQL 需要独占 33306，默认路线不使用 Docker 或真实外部系统。

|工程或套件|实际入口与目的|日常 / Full|数据、依赖和限制|
|---|---|---|---|
|src/modules/admin/ZhonTai.Admin.Tests/ZhonTai.Admin.Tests.csproj|run-p0-gate.ps1，鉴权、Host、权限、业务、迁移及隔离|P0Gate Required 排除 MySql / 含 MySql|合成数据，Full 在临时实例执行。标签外用例未计入|
|src/modules/company/HWJY.Marketing.Tests/HWJY.Marketing.Tests.csproj|Platform03/Check-Projects.ps1 渠道、营销、身份及契约|运行 / 运行|独立 TRX，非正式兑付|
|tools/Nanda.Segments/Tests/Tests.csproj|同上，分段引擎|运行 / 运行|合成，未连源|
|src/collectors/HWJY.Collector.Offline.Tests/HWJY.Collector.Offline.Tests.csproj|同上，模拟来源与失败恢复|运行 / 运行|控制台 TOTAL PASS|
|src/collectors/HWJY.Collector.Collect02.Tests/HWJY.Collector.Collect02.Tests.csproj|同上，采集流水线|Build Only / Build Only|专属来源及 ODS 夹具另验|
|tools/I02.Worker、tools/Hwjy.G1、Nanda.Agent|同上，Worker 与 Agent|Build Only / Build Only|接入和发布需额外授权|
|ui/zhontai.ui.admin.vue3/tests|pnpm run test，Node 前端行为与接口|运行 / 运行|另有 lint、typecheck、build，不计测试数|
|Special|工程规则、路径、清理、子进程和解析器反例|专项|Windows 需支持符号链接与目录联接。使用临时样例|
|Browser|构建后运行 testing/browser.cjs|专项|Edge、可解析的 playwright-core，临时上下文拦截外站。只验证登录表单|
|development/session.ps1 -Verify|三服务启动、异常退出、冲突与身份验证|专项|独占临时 MySQL，空库，只判断 live|
|tools/g1、Hwjy.G2、CodeTrace、mkt02、Mkt05、data01、ndproduct|各自 Proof、演练和浏览器脚本见[工具目录](../README.md)|专项|需审查独立 Docker、合成夹具、历史模板和来源授权。Full 不代表这些现场链路|
|Platform03、a01-install-r1、a01-install-v2、a04-delivery|试装、生命周期、备份和恢复|专项|独立解压、固定模板与专属实例，禁止覆盖旧包|

质量门禁沿用 [QUALITY-GATE](../QUALITY-GATE.md)。每次调度结果在 artifacts/quality/批次/summary.json，原门禁的 TRX 用随机名。前端日志在下一轮可能刷新，归档先保存本轮。空集、失败、跳过、报告缺失均不能作通过依据。未执行和 Build Only 不计通过。独立测试新增时登记完整工程路径、命令、合成夹具和在门禁中的位置。

本地以 refs/heads/develop 与 HEAD 的共同祖先为默认比较点，也可 check -Base 指定当前 develop 完整 SHA 执行严格整合。CI 拉取完整历史，PR 使用目标 SHA，push 使用 before，标签、定时及手动事件须提供核准变量 HWJY_DB_BASELINE_SHA。数据库与工程检查共用同一选择器。Backend 和 All 执行 python -B tools/db/test_catalog.py 及 Release 工具构建。缺完整基线返回非零。存量工具保留历史位置，新增违规目录、未登记入口或个人路径均阻断。

## 登记独立工程

用仓库相对路径填写表格首列，补全运行方式、门禁范围、依赖与隔离条件。工程路径含 test（忽略大小写）或声明 IsTestProject、Microsoft.NET.Test.Sdk 时必须登记。运行 python -B tools/quality/engineering.py --list-trx 查看自动执行列表。Backend 和 All 通过 Platform03 对每个标准测试工程运行 Release 测试，校验独立 TRX、非零执行数和全部通过。

Admin 仍由 P0 按标签执行，Offline 仍检查控制台非零结果，Collect02 仅构建。新增非标准运行器或需要专属资源的工程须先评审独立入口、隔离条件和结果断言，同步更新测试发现逻辑及本表，禁止在日常门禁中接入真实资源。
