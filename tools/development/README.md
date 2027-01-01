# 新成员上手与日常速查

## 第一次准备

使用 Windows、Git、PowerShell 7.5+、Python 3.12+、.NET 10 SDK、Node 24 和 pnpm 11.25.0。先确认仓库访问权，在本人独占的空项目目录执行。获取源码只需一次。不要在现有开发目录内嵌套克隆。

~~~powershell
git clone --branch develop https://github.com/LayDreamer/HWJY.git Source
Set-Location Source
./tools/hwjy.ps1 doctor
New-Item -ItemType Directory -Path ../Runtime -Force
. ./tools/New-DevSigning.ps1 -OutputDirectory (Join-Path (Resolve-Path ../Runtime) DevSigning)
dotnet restore src/ZhonTai.sln --disable-parallel
Push-Location ui/zhontai.ui.admin.vue3
pnpm install --frozen-lockfile --config.package-import-method=copy
Pop-Location
./tools/hwjy.ps1 build
./tools/hwjy.ps1 test -Mode Local
~~~

已有签名不要再生成。重新开终端时从本树 Runtime/DevSigning 读取，或在当前进程指定获准的 HWJYSigningRoot。工具生成七个开发签名，拒绝覆盖及检出内路径。CI 用每作业独立目录。克隆步骤与正式私有配置交付须由有访问权的成员执行。

## 启动一次本机隔离会话

指定 ADMINCORE_MYSQL_BIN 为已核验的 Windows MySQL 8.4.11 bin 绝对目录，留空则沿用原启动器下载。确认 33306 空闲。运行 `pwsh -NoProfile -File tools/development/session.ps1`。它调用 ci-mysql.ps1 在本树 Temp 创建一次性四库，验证目录、端口、进程和 UUID。仅在打开的子终端执行下表的启动和停止。运行结束先停服务，再输入 exit。切勿直接关闭窗口。错误退出保留现场，核实 process.json 及进程身份，禁止按名字杀进程。

该会话初始为空库，用于服务存活与端口联验。启动不会灌入管理员、执行迁移或创建业务表。业务数据准备和登录回归由 Full 的专用夹具完成，两者串行。需要完整日常业务数据时按[数据库说明](../../database/README.md)申请专属开发环境和非默认账号，沿用 [start-dev](../start-dev.ps1) 与根 README 的前端命令。原开发入口固定端口与交互凭据仅用于获准环境。主机现有托管栈沿用其管理器，不归此脚本接管。

## 一页速查

下表命令在 Source 执行，统一前缀 `./tools/hwjy.ps1`。All 是默认目标。

|我要做什么|参数|范围和风险|
|---|---|---|
|查环境、状态|doctor 或 status|只读，检查工具、签名、端口和管理记录。缺项看输出|
|启动组合|start|隔离终端内启动 API、Worker、前端。只用回环地址|
|分别启动|start -Target Api 或 Frontend 或 Worker|在 -Target 后选一个。单开前端前确认 API 端口归属|
|停机或重启|stop 或 restart -Target Frontend|校验本树、启动标记、可执行文件、PID 和启动时间。停止用进程句柄，先确认无在途工作|
|构建|build 或 build -Target Tools|Release，前者同时跑前端。Tools 编译已跟踪的工具项目|
|快速、完整回归|test -Mode Local 或 test -Mode Full|Full 创建专属 MySQL。另跑 ./tools/run-dependency-audit.ps1|
|规范、负例|check 或 test -Mode Special|提交差异和工作区一起检查|
|查库入口|database|只转发同树 database.ps1，缺失则退出 1。例如 database list 或 database validate。写库需单独授权|
|安全回收|clean -WhatIf|默认预览。确认本树无使用者后 clean -ConfirmClean。仅对清单中新生成且内容未变的项目 PDB 生效|
|排错|status|查 Runtime/engineering 下同批 .err 和 .out、artifacts/quality 下日志。端口冲突时改专属 profile，禁止停止别人的服务|

第一次启动失败先检查当前签名、Release 输出、profile、证据路径和缺失配置。JWT 用本次进程独立随机材料。前端只做静态开发时也不要把实验账号发送到其他地址。PID 变化时先核实 CIM、启动时间和真实监听归属，拒绝手工改 PID。仅当本树没有活跃服务并完成证据保存后再处理过期状态。pnpm 审计 fetch failed 时检查当前进程代理、用户配置和受信任证书，禁止关闭 TLS 校验。

## 目录与新增规则

- src 放后端、Contracts、Collector 和独立测试。ui 放 Vue、接口类型和前端 tests。deploy 放部署模板。database 的清单、SQL、历史及回滚只走专项流程。tools 按[登记表](../README.md)选择类别。源码内只保留框架需要的 bin、obj、node_modules、dist，禁止提交。
- 受控 docs 维护需求及验收，仓内只写可公开的工程说明。Worktrees 按并行任务独占 Source、Runtime、Temp、Evidence。SDK 与获准的只读缓存可共享，私钥不得复制。浏览器配置、端口、日志、实例、网络、卷、构建与报告不可共享写入。变更前后搜索脚本、工程、资源清单和 CI 引用。
- Runtime 长期保存个人配置和签名。Temp 存临时建库和验证夹具，完成后按实例证据回收。artifacts/quality 保存门禁和本轮 GUID 结果，清理命令不删除报告、库、上传、备份、私钥、配置或其他工作树。新增功能同步维护契约、类型、文档与正反例，测试命令登记到[测试矩阵](../testing/README.md)。

## 配置来源和覆盖

|设置|来源与优先级|缺失和安全边界|
|---|---|---|
|HWJY_RUNTIME_ROOT|显式 -RuntimeRoot 优先，其次进程变量，最后 Source 同级 Runtime。非 Source 名称给同级目录加检出名前缀|仅接受同级默认目录或其短横线后缀，拒绝路径越界和链接。各运行命令使用同一配置|
|Api、Frontend、Worker|可复制[端口模板](../environment/profile.example.json)到所选 Runtime/engineering/profile.json|缺失取 28110、28120、28130，预留相邻端口。合法范围 20000 至 32000|
|HWJYSigningRoot|进程指定的私有目录优先|缺签名时构建失败，禁止复制主机私钥|
|ADMINCORE_CONFIGCENTER_PATH|HostApp 先加载 appsettings 和环境后缀，随后加载 ConfigCenter 基础及当前环境文件，各层按名排序。绝对路径覆盖默认目录|隔离启动拒绝继承外部目录，只向本次子进程注入受控副本与端口|
|DbConfig__ConnectionString、DbConfig__Dbs__0__ConnectionString|仅 Development 最后覆盖主库与日志库。隔离子进程取 ADMINCORE_HOST_MYSQL 和 ADMINCORE_HOST_MYSQL_LOG|敏感，必须成对。禁止继承其他开发连接，绝不回退 3306|
|ADMINCORE_ACCEPTANCE_INSTANCE_STATE、ADMINCORE_ACCEPTANCE_SERVER_UUID、ADMINCORE_ACCEPTANCE_DATA_DIRECTORY|ci-mysql 在本次会话写入，另生成 ADMINCORE_T4_MYSQL 与 ADMINCORE_ACCEPTANCE_MYSQL|测试专属，缺失阻断。禁止手填身份或复用上次实例|
|JwtConfig__SecurityKey|隔离 API 和 Worker 分别随机生成并仅注入子进程|敏感。正式部署另行提供密钥，禁用示例身份|
|VITE_API_URL、VITE_OPEN、VITE_PORT|进程值优先，依次补充 .env.模式.local、.env.模式、.env.local、.env。统一启动传回环 API 和严格端口，关闭自动打开|前端可见，禁止放凭据|
|ADMINCORE_RELEASE_MYSQL|发布工具专用进程变量|敏感。只在获准的隔离发布作业提供。日常启动不读取|

Development、实验、自动化、集成、Production 分开。正式发布按独立配置、签名、迁移清单、部署及恢复证据审查。试装模板依赖固定路径或摘要时禁止改写校验。新增环境变量同步补充本表及无真实值模板。

开发机执行 ./tools/hwjy.ps1 check 进行本地检查。仅在候选提交已包含独立的本地 develop 目标后使用 check -Base 指定完整提交。CI 受控检查点 HWJY_DB_BASELINE_SHA 及各类事件见[质量门禁](../QUALITY-GATE.md)。数据库增量、实验和合成种子参数见[操作手册](../../database/OPERATIONS.md)。
