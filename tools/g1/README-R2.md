# 南大采集中心 R3 运行手册

只在授权的独立开发机上执行。命令从 G103/Source 运行，使用 PowerShell 7、.NET 10、Docker Desktop Linux、锁定的 pnpm 依赖、Chrome 和原本机样本包。先校验当前工作树与本机三库归属。不要把现场地址或账号写到本机槽位。所有命令不接旧系统。

## 本机操作

~~~powershell
pwsh -NoProfile -File tools/g1/Sandbox.ps1 -EnableLocalMock -Action Check
pwsh -NoProfile -File tools/g1/Sandbox.ps1 -EnableLocalMock -Action Quiesce
pwsh -NoProfile -File tools/g1/Sandbox.ps1 -EnableLocalMock -Action Init
pwsh -NoProfile -File tools/g1/Sandbox.ps1 -EnableLocalMock -Action Start
~~~

首次建库跳过 Check 和 Quiesce。本机入口 http://127.0.0.1:18501/platform/system/g1-center ，就绪页 http://127.0.0.1:18502/health/ready 。来源、采集库与主库端口依次为 35501、35502、35503。实例、密钥与备份在仓库外 Runtime/G103-R1/lab。禁止显示或分发。仅 operator 办理，reviewer 异人复核。reader 只读授权子集。配置和清册变更有版本校验，撤销后旧组整体退役，重新授权后必须全量采集。清册对象只能在批准键集合内操作，空清册拒绝。

- Accept 执行原完整链路及 History、Policy、Related。会停止本槽应用、创建独立临时库、执行授权及中断演练、更改合成样本并保留备份。先确保无人操作、磁盘充足，结束后用 Start 恢复。只看现有数据用 Verify。History 使用新建的动态回环 MySQL 5.7.44，独立销毁本次容器。
- Quiesce 停止领取任务并等待在途任务，Stop 再停三库、保留卷。超时先查心跳、进程归属、任务和发布检查点。断开后使用相同调度键，快照丢失必须重新领取并从头读。已发布但未投影的任务由 Worker 补偿，已提交的投影只补确认。禁止清空检查点、手工改成功或混合恢复不同时间点的数据。
- 完整副本演练必须使用新建的独立槽位。在单独 PowerShell 设置 HWJY_G1_R2_CLONE=isolated 后执行同一 Init。确认 35511–35513 与 18511–18512、卷、UUID 和实例标签。退出该 PowerShell。在正常环境执行 pwsh -NoProfile -File tools/g1/Replica.ps1 -EnableLocalMock -DestinationTag <新槽位标签>。只允许恢复到无任务、无映射的新副本。成功后保持副本停写，复核完在副本环境运行 Stop。备份与密钥不进入交付件。
- 使用 main.v7.json 和 ods.v6.json。旧版 R1 可读，007 保留历史生效号，008 推进来源配置版本。迁移部分失败时冻结写入，校验清单、实表及记录，优先在全新隔离实例恢复升级前双库与对应构建。存在历史事实不得直接 down。保留所有发布、前驱、清册版本、失败批和隔离暂存。临时投影文件随句柄关闭清除，未确认的孤儿文件、备份、持久历史只盘点，不自动删除。

## 独立宿主准备

1. 使用受控构建目录内 Hwjy.G1.dll 与同目录 HWJY.Collector.Nanda.dll。以受限服务身份运行。生产菜单、角色、目录、采集过程与用户授权必须单独审核发布，不可执行本机启动器或导入本机授权种子。
2. 从 formal.disabled.json 生成服务私有配置，填写批准编号、组织、实例族、每组别名和永久对象 ID、企业、清册、版本、TLS 证书路径引用与各账号密钥引用。只允许内置白名单。批准后由受保护宿主提供绝对路径 HWJY_FORMAL_PROFILE 和内容 UTF-8（无 BOM）小写 SHA256 HWJY_PROFILE_SHA256。不得并设 HWJY_G1_LOCAL。默认关闭，无自动降级。来源账号仅允许 SELECT，以服务器 UUID、库及 CURRENT_USER 核验。目录中角色是逻辑名，采集过程的 agent 必须与实际账号一致。
3. DBA 预置受控主库、ODS、对象、检查点和岗位策略后，使用 dotnet Hwjy.G1.dll preflight 检查配置、字段、只读权限、执行计划和预算。失败时禁用关联整组，查计划和权限，禁止给旧系统加索引。本机无法证明现场满足条件。
4. 由独立进程管理器前台运行 dotnet Hwjy.G1.dll --worker，监管异常退出和重启退避。dotnet Hwjy.G1.dll health 检查主库锁、租约和 ODS，来源使用 preflight 单检。发送 Ctrl+C 或 SIGTERM 排空，确认退出再更换构建。Windows 需具备控制台停止转发的服务包装器，未安装到正式服务器。
5. 仅用于证据核查。六组快照不提供全局同一时点。追溯、导出、历史物化和临时文件预算均有限，超限时缩小范围或单独设计分区。禁止以交易、中奖、库存、支付、核销或权益证据直接入账。

## R3 复验与升级

- 在独立 pwsh 中用 HWJY_G1_KIT 指向经批准的原始本机样本包，或放在当前项目的上级目录。Check 验证包摘要。先 Quiesce 并保留配套双库备份和旧构建，再 Init。单独 Upgrade 只适合已经构建且已停写的槽位。
- ODS 20261229.116 新增 int_nd_floor 和 int_nd_permit，替换 sp_nd_publish。升级前停旧 API、Worker 和全部采集子进程，禁止新旧混跑。升级后重新授予采集账号过程执行权限及中心账号版本表读写、许可表读插权限。只在未签发且无活动任务的空环境使用版本回退，已有数据恢复配套版本，核验两库后才能放行。
- 先在 ODS 单调推进来源授权版本，再提交主库授权、审计、任务取消和可见性。提交失败或应答不明时保留原请求键、内容和版本重试，核对策略日志和两边版本。禁止降低 ODS 版本。旧任务不得重试，重新授权后执行全量。临时失联、状态不能确认时冻结相关组，恢复后优先处理未完成的授权操作。
- 使用 Sandbox.ps1 -EnableLocalMock -Action Race 在专用 18501 槽停服务运行两轮同步测试。会改变合成清册、授权版本和历史，最终恢复清册并重新全量。Interrupt 覆盖丢锁、接管和进程中断。操作后 Verify 再 Start。
- 正式配置隔离演练需空闲 18602/18603、两个本机镜像和本地依赖。在不带现场变量的独立 pwsh 中执行下列命令。临时测试工程只初始化一次性实例。正式进程走 ConfiguredRuntime、真实 Admin Host、六个只读来源身份和六个仅执行过程的采集身份。运行私有文件留在仓库外，不分发。脚本会对本次新建容器注入失败并按标签停止容器。

~~~powershell
$env:HWJY_G1_LAB_SLOT='r1'
dotnet build src/ZhonTai.sln -c Release -m:1
dotnet build tools/g1/Proof -c Release -m:1
pwsh -NoProfile -File tools/g1/FormalProof.ps1 -EnableLocalMock
~~~

- 恢复时重建例程会清除 EXECUTE。Replica.ps1 在独立空槽校验和导入后按本机固定过程清单补回权限。检查主库和 ODS 对账、模拟 API 与 Worker、历史读取，重新放行任务前另做一个小组全量采集确认。不得向现场复制本机授权。
- 本机 Web 启动器显式设置 VITE_G1_LOCAL_MOCK 标识，仅用于界面提示。其他环境显示证据提示，不依赖这个值决定服务端权限。
