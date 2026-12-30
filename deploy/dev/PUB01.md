# 组织商品与单位隔离验证

供本机合成数据试验使用。使用 PowerShell 7.5+、.NET 10、Docker Desktop Linux 以及 Compose 指定的镜像。在仓库根目录还原依赖、构建 Web，再准备独立安装目录。输出路径必须为空且位于源码之外。

```powershell
dotnet publish src/modules/admin/ZhonTai.Admin.Host -c Release -o artifacts/dev/api
dotnet publish tools/Hwjy.Init -c Release -o artifacts/dev/init
Push-Location ui/zhontai.ui.admin.vue3
pnpm install --frozen-lockfile
pnpm run build
Pop-Location
pwsh -NoProfile -File tools/package-pub01.ps1 -Destination $Destination
```

检查压缩包哈希，解压到全新目录。以下操作都在解压根执行。确认 33307、19511 和 19512 空闲，使用本机专属容器、网络和卷。任何一步失败即停止，先保留身份文件和日志。

```powershell
pwsh -File deploy/dev/pub01.ps1 Install
pwsh -File deploy/dev/pub01.ps1 Check
pwsh -File deploy/dev/pub01.ps1 Rollback
pwsh -File deploy/dev/pub01.ps1 Recover
pwsh -File deploy/dev/pub01.ps1 Check
pwsh -File deploy/dev/pub01.ps1 Fixtures
pwsh -File deploy/dev/pub01.ps1 Start
```

Web 入口为 http://127.0.0.1:19511/ 。本机试验关闭滑块，保留登录与授权。凭据仅限本机，禁止分发 .pub01。先获取 scope，其余请求传入打开页面时的 expectedOrgId。写操作使用非零 UUID 作为 Idempotency-Key。切换组织或撤权后清空旧视图，核对操作结果。只允许在原组织原参数下重试同一标识。

使用 `pwsh -File deploy/dev/pub01.ps1 Stop` 停止 Web 和 API，保留数据库。只在空库、尚未授权且已核实备份时通过上述 Rollback 演练回退，状态为 RolledBack 后方可 Recover。已有档案、回执或角色授权时保留原卷，从备份另库恢复。中断时检查停写、连接、账号锁、迁移记录和真实表结构，禁止手工运行 down SQL。
