# HWJY-PLATFORM-03 独立候选版

仅限 Windows x64 本机合成试装。沿用 INTEGRATION-02 固定摘要的静态 Web、部署模板、迁移和 ICatalog v1-r1 探针，重新发布本批 Host、初始化工具、A05 与 Worker。未纳入 MKT-BATCH-04 或 DATA-BATCH-02。禁止接入正式数据库。合成授权的原有有效期截至 2027-02-01。

先核对外部 ZIP 摘要，再解压到本人专用本地空目录。需要 PowerShell 7.5、.NET 与 ASP.NET Core 10、Node 24、Docker Desktop 的 desktop-linux、本机 mysql:8.4.11。PUB 还需模板中固定摘要的 ASP.NET 和 nginx 镜像。运行目录不能共享、转发或提交。四处 FreeScheduler 2.1.5 已随包校验。不要设置外部数据库、认证、Docker 地址和其他模式的环境变量。只使用本机回环与容器内部 TLS，不附生产证书。

## 持久模式

在解压根目录使用 pwsh -NoProfile -File ./Platform03.ps1 后接下列动作。每套实例用一份新解压目录。

1. Version 核对清单。Setup 生成本机授权与四个独立数据卷，完成初始化并输出 Web、API 地址。Status 列出实例，Health 检查服务。WriteSample 在首次验证时登记同组织两个主体，VerifySample 读取核对。
2. Stop 停应用和四库，Start 恢复。Restart 依次执行两步，Rebuild 仅替换本实例的数据库容器并保留网络和原卷。维护前先完成独立备份。
3. Backup -BackupDirectory D:\受限备份\新批次 在停写、正常停库后生成当前 Windows 用户 DPAPI 保护的四份冷备和索引，结束时保持停机。禁止混用批次。先将五个文件保存在同一受限目录。原实例可直接 Start。
4. 恢复须在另一份同版本新解压目录执行 Restore -BackupDirectory D:\受限备份\新批次。只支持同一 Windows 用户和相同镜像。恢复后执行 Health 和 VerifySample。任一步失败保留 Lab、Evidence 和原备份，先核验容器、端口、日志和卷，禁止覆盖重试。
5. Upgrade 为独立 p03_probe 表增加可空列。Rollback 仅在新列未承载数据时撤回。业务历史及共享迁移不变。Uninstall -ConfirmUninstall 移除本套容器和空网络，保留数据卷及本地状态，恢复使用事先验证的备份。

快速模式在另一份新解压目录执行 Split.ps1 Setup、Health、Stop、Start、Retire。该模式三个分库使用 tmpfs，Stop 只停应用。PUB 模式在新目录执行 AB02.ps1 Setup、Verify、Restart、Health、Stop，使用回环 19511、19512、33307。禁止混用三种模式。

## 从本批工作树打包

使用 .NET 10 SDK、Python 3、独立开发签名和还原目录。在 Source 运行 tools/Platform03/Publish.ps1 -Template <已校验的I02安装包> -BuildDirectory <独立新目录> -Output <新安装包路径>。模板按整包和各文件双重摘要固定。安装包不依赖构建机的 NuGet 目录。后续整合必须重新核验静态前端与迁移、依赖和基线。
