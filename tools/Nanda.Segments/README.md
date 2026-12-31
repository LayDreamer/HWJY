# 南大 T0 前分段候选

仅用于本地合成验证。没有注册到 Host、Worker、菜单、迁移或正式 Agent。Lab 的 root 权限只供一次性容器造数与故障注入，Run.ps1 每批生成独立凭据。不要把实验 DDL、账户或启动器部署到共享环境。disabled.json 只描述待审批的外置参数，不能启动。

## 复验

使用 .NET 10、PowerShell 7 和本机预置的 mysql:5.7.44、mysql:8.4.11。在当前目录使用独占、可写的临时输出 $out 和本批证据目录 $ev。不得指向他人的执行目录。运行前核对 Docker 可用内存与并发。

~~~powershell
dotnet build Lab -c Release --artifacts-path $out -m:1
dotnet test Tests -c Release --artifacts-path $out -m:1
$dll = Join-Path $out 'bin/Lab/release/Lab.dll'
pwsh -NoProfile -File Lab/Run.ps1 -Assembly $dll -Evidence $ev -Mode recovery
pwsh -NoProfile -File Lab/Run.ps1 -Assembly $dll -Evidence $ev -Mode capacity
dotnet $dll handover $synthetic
~~~

默认引用同一检出的 Core 和只读 NandaSnapshot。复验 READY-02 时，在构建命令加 -p:CollectorRoot=<已校验的本批副本下的src/collectors绝对路径>。每个版本各用一个输出路径，避免混用。recovery 会将可供最后一条命令使用的 synthetic.json 写入证据批次子目录。离线模式退出 0 表示模拟条件满足，3 表示需要复核，1 表示输入或执行失败。只可使用受控合成材料。

## 调用边界

Runner 接收每次调用新建并打开的来源、采集库连接工厂。调用方提供固定批号、Plan、取消信号，并先在实验控制表登记授权摘要。失败由调用方核对状态并重投原批号。无需在进程中缓存凭据或令牌。恢复会重新检查已读前缀，不能将两次快照直接拼接。范围、版本、主键清册均参与指纹。每库单流，同一批的写入由数据库时钟和 epoch 保护。

只消费 ods_visible 和已发布的 ods_changes。ods_status 提供耗时、重试、完成段数、错误类型、发布状态。ods_item 属于内部暂存及归档。生产权限须由整合方以受控过程重新实现。Handover.Evaluate 对两次相邻已发布的受控导出进行核对，报告中的 SIM 凭证只标识演练。禁止按清单发奖、扣减、重开旧业务或恢复旧端取数。
