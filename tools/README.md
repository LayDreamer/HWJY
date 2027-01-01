# 工具索引

先读[日常操作与配置](development/README.md)、[测试矩阵](testing/README.md)和[数据库约束](../database/README.md)。运行 help 查看参数。新增工具按职责放 development、environment、build、deployment、collection、testing、quality、diagnostics、experiments、db 或 common。禁止新增任务编号式一级工具目录。每个入口按下表九列登记，中文用途、环境、参数、示例、影响及授权条件均须填写。已有试装包、实验和采集工具保持原调用关系。

~~~powershell
./tools/hwjy.ps1 help
./tools/hwjy.ps1 doctor
./tools/hwjy.ps1 check
./tools/hwjy.ps1 test -Mode Local
./tools/hwjy.ps1 clean -WhatIf
~~~

表内给出安全查看、语法分析或编译示例，便于先核实参数。库脚本按调用方传参，不要直接执行。风险按可触达的能力保守分类，间接调用还需查上层授权。高风险项目的运行、真实连接、试装、发布和恢复必须另行批准。PS7 指 Windows PowerShell 7.5+。浏览器脚本另需对应浏览器与 Playwright，实验另需独立配置及其原定容器或本机实例。旧入口与转发均保留，新增项不承诺历史兼容。

|实际入口|用途|类别|环境|参数提示|查看或构建示例|库 / 服务影响|风险与授权|兼容|
|---|---|---|---|---|---|---|---|---|
|`tools/database.ps1`|迁移管理与历史保护，见操作手册与 test_catalog|数据库|PS7、Python 3.12+、.NET 10|Action、Profile、Database、Version、Module、Name、Task、ConfirmWrite、AllowExperiment、BaselineSha、Integration|`./tools/hwjy.ps1 database help`|init、upgrade、rollback、recover 写库，new 写源码|高·专属验收实例和明确授权|统一入口|
|`tools/db/catalog.py`|离线校验与编译，由 test_catalog 覆盖|数据库|Python 3.12+、Git|validate、list、compile、new|`python -I tools/db/catalog.py validate`|不写库，new 生成增量|低·增量须评审|内部|
|`tools/db/export-legacy.ps1`|导出历史原件，逐件对照 history.json|数据库|PS7、Python 3.12+|Destination 未存在的外部路径|`Get-Help ./tools/db/export-legacy.ps1`|不写库，写出副本|中·需归档授权|旧布局|
|`tools/db/test_catalog.py`|历史对象、变更保护和模拟事件回归|测试|Python 3.12+|可选 -v|`python -B tools/db/test_catalog.py -v`|不写库，临时夹具|低·日常|Backend 和 All|
|`tools/quality/quality-gate-plan.ps1`|质量范围选择，先通过可信基线检查|质量|PS7、Git|EventName、EventPath、RepositoryRoot、LibraryOnly|`Get-Help ./tools/quality/quality-gate-plan.ps1`|不写库，CI 只读|中·CI|保留顶层入口|
|`tools/quality/test-quality-gate-plan.ps1`|路由与历史复用反例|测试|PS7、Git|无|`./tools/test-quality-gate-plan.ps1`|不写库，独立临时仓库|低·日常|保留顶层入口|
|`tools/AdminCore.P0.Release/AdminCore.P0.Release.csproj`|迁移计划及发布 · AdminCore.P0.Release|数据库|.NET 10|Release|`dotnet build tools/AdminCore.P0.Release/AdminCore.P0.Release.csproj -c Release`|查上层 / 查上层|高·需专项授权|原位|
|`tools/CodeTrace/Audit.ps1`|码关系和追溯 · 审计|实验|PS7|按调用方|`Get-Help ./tools/CodeTrace/Audit.ps1`|查上层 / 查上层|高·需专项授权|原位|
|`tools/CodeTrace/CodeTrace.csproj`|码关系和追溯 · CodeTrace|实验|.NET 10|Release|`dotnet build tools/CodeTrace/CodeTrace.csproj -c Release`|涉及 / 查上层|高·需专项授权|原位|
|`tools/CodeTrace/Full.ps1`|码关系和追溯 · 全量演练|实验|PS7|Reference|`Get-Help ./tools/CodeTrace/Full.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/CodeTrace/Lab.ps1`|码关系和追溯 · 实验入口|实验|PS7|Action|`Get-Help ./tools/CodeTrace/Lab.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/CodeTrace/Serve.ps1`|码关系和追溯 · 启动服务|实验|PS7|按调用方|`Get-Help ./tools/CodeTrace/Serve.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/CodeTrace/Verify.ps1`|码关系和追溯 · 核验|实验|PS7|按调用方|`Get-Help ./tools/CodeTrace/Verify.ps1`|查上层 / 查上层|高·需专项授权|原位|
|`tools/CodeTrace/api.cjs`|码关系和追溯 · api|实验|Node 24|按调用方|`node --check tools/CodeTrace/api.cjs`|涉及 / 查上层|高·需专项授权|原位|
|`tools/CodeTrace/browser.cjs`|码关系和追溯 · 浏览器验收|实验|Node 24|按调用方|`node --check tools/CodeTrace/browser.cjs`|查上层 / 涉及|高·需专项授权|原位|
|`tools/CodeTrace/pages.cjs`|码关系和追溯 · pages|实验|Node 24|按调用方|`node --check tools/CodeTrace/pages.cjs`|查上层 / 查上层|高·需专项授权|原位|
|`tools/Hwjy.G1/Hwjy.G1.csproj`|采集命令与引导 · Hwjy.G1|采集|.NET 10|Release|`dotnet build tools/Hwjy.G1/Hwjy.G1.csproj -c Release`|查上层 / 查上层|高·需专项授权|原位|
|`tools/Hwjy.G2/Hwjy.G2.csproj`|可靠消息与事务 · Hwjy.G2|测试|.NET 10|Release|`dotnet build tools/Hwjy.G2/Hwjy.G2.csproj -c Release`|涉及 / 查上层|高·需专项授权|原位|
|`tools/Hwjy.Init/Hwjy.Init.csproj`|初始化与身份校验 · Hwjy.Init|安装恢复|.NET 10|Release|`dotnet build tools/Hwjy.Init/Hwjy.Init.csproj -c Release`|涉及 / 查上层|高·需专项授权|原位|
|`tools/I02.Worker/I02.Worker.csproj`|合成数据分库投影 · I02.Worker|实验|.NET 10|Release|`dotnet build tools/I02.Worker/I02.Worker.csproj -c Release`|查上层 / 查上层|高·需专项授权|原位|
|`tools/Mkt05/Publish.ps1`|活动配置与恢复 · 发布|实验|PS7|按调用方|`Get-Help ./tools/Mkt05/Publish.ps1`|查上层 / 查上层|高·需专项授权|原位|
|`tools/Mkt05/boundaries.py`|活动配置与恢复 · boundaries|实验|Python 3|按调用方|`python -B -m ast tools/Mkt05/boundaries.py`|查上层 / 查上层|高·需专项授权|原位|
|`tools/Mkt05/browser.cjs`|活动配置与恢复 · 浏览器验收|实验|Node 24|按调用方|`node --check tools/Mkt05/browser.cjs`|查上层 / 涉及|高·需专项授权|原位|
|`tools/Mkt05/check.py`|活动配置与恢复 · check|实验|Python 3|按调用方|`python -B -m ast tools/Mkt05/check.py`|涉及 / 查上层|高·需专项授权|原位|
|`tools/Mkt05/client.py`|活动配置与恢复 · 客户端|实验|Python 3|按调用方|`python -B -m ast tools/Mkt05/client.py`|查上层 / 查上层|高·需专项授权|原位|
|`tools/Mkt05/extend.py`|活动配置与恢复 · extend|实验|Python 3|按调用方|`python -B -m ast tools/Mkt05/extend.py`|涉及 / 查上层|高·需专项授权|原位|
|`tools/Mkt05/lab.py`|活动配置与恢复 · 实验入口|实验|Python 3|按调用方|`python -B -m ast tools/Mkt05/lab.py`|涉及 / 涉及|高·需专项授权|原位|
|`tools/Mkt05/recovery.py`|活动配置与恢复 · 恢复|实验|Python 3|按调用方|`python -B -m ast tools/Mkt05/recovery.py`|查上层 / 查上层|高·需专项授权|原位|
|`tools/Mkt05/verify_real.py`|活动配置与恢复 · verify_real|实验|Python 3|按调用方|`python -B -m ast tools/Mkt05/verify_real.py`|查上层 / 查上层|高·需专项授权|原位|
|`tools/Nanda.Segments/Engine/Nanda.Segments.csproj`|分段处理与验证 · Nanda.Segments|采集|.NET 10|Release|`dotnet build tools/Nanda.Segments/Engine/Nanda.Segments.csproj -c Release`|查上层 / 查上层|高·需专项授权|原位|
|`tools/Nanda.Segments/Lab/Lab.csproj`|分段处理与验证 · 实验入口|采集|.NET 10|Release|`dotnet build tools/Nanda.Segments/Lab/Lab.csproj -c Release`|涉及 / 查上层|高·需专项授权|原位|
|`tools/Nanda.Segments/Lab/Run.ps1`|分段处理与验证 · 运行|采集|PS7|Mode,Assembly,Evidence|`Get-Help ./tools/Nanda.Segments/Lab/Run.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/Nanda.Segments/Tests/Tests.csproj`|分段处理与验证 · Tests|采集|.NET 10|Release|`dotnet build tools/Nanda.Segments/Tests/Tests.csproj -c Release`|查上层 / 查上层|高·需专项授权|原位|
|`tools/New-DevSigning.ps1`|生成外置开发签名|构建|PS7|OutputDirectory|`Get-Help ./tools/New-DevSigning.ps1`|无直接证据 / 无直接证据|中·按环境授权|转发|
|`tools/Platform03/Build.py`|平台试装与独立项目验证 · 打包|安装恢复|Python 3|按调用方|`python -B -m ast tools/Platform03/Build.py`|涉及 / 涉及|高·需专项授权|原位|
|`tools/Platform03/Check-Projects.ps1`|平台试装与独立项目验证 · 发现已登记的独立测试并执行或按专属流程构建|测试|PS7、Python 3.12+|Results|`Get-Help ./tools/Platform03/Check-Projects.ps1`|无直接证据 / 无直接证据|中·按环境授权|原位|
|`tools/Platform03/Platform03.ps1`|平台试装与独立项目验证 · Platform03|安装恢复|PS7|Action,BackupDirectory,ConfirmUninstall|`Get-Help ./tools/Platform03/Platform03.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/Platform03/Publish.ps1`|平台试装与独立项目验证 · 发布|安装恢复|PS7|Template,Output,BuildDirectory|`Get-Help ./tools/Platform03/Publish.ps1`|查上层 / 查上层|高·需专项授权|原位|
|`tools/Platform03/Test-Instances.ps1`|平台试装与独立项目验证 · Test-Instances|安装恢复|PS7|Evidence,Kit,SecondSource,PWD|`Get-Help ./tools/Platform03/Test-Instances.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/Platform03/Test-Lifecycle.ps1`|平台试装与独立项目验证 · Test-Lifecycle|安装恢复|PS7|Evidence|`Get-Help ./tools/Platform03/Test-Lifecycle.ps1`|查上层 / 涉及|高·需专项授权|原位|
|`tools/Platform03/dual.cjs`|平台试装与独立项目验证 · dual|安装恢复|Node 24|按调用方|`node --check tools/Platform03/dual.cjs`|查上层 / 查上层|高·需专项授权|原位|
|`tools/a01-install-r1/Manage.ps1`|第一代试装与回放 · 操作入口|安装恢复|PS7|Action,Module,Run,MySqlBinaryDirectory|`Get-Help ./tools/a01-install-r1/Manage.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a01-install-r1/Replay.ps1`|第一代试装与回放 · 回放|安装恢复|PS7|Run,Execute|`Get-Help ./tools/a01-install-r1/Replay.ps1`|查上层 / 涉及|高·需专项授权|原位|
|`tools/a01-install-r1/StopTrace.ps1`|第一代试装与回放 · StopTrace|安装恢复|PS7|按调用方|`Get-Help ./tools/a01-install-r1/StopTrace.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a01-install-r1/accept5.ps1`|第一代试装与回放 · accept5|安装恢复|PS7|Run,Phase|`Get-Help ./tools/a01-install-r1/accept5.ps1`|查上层 / 涉及|高·需专项授权|原位|
|`tools/a01-install-r1/accept6.ps1`|第一代试装与回放 · accept6|安装恢复|PS7|Run,EnableLocal,SkipBuild,Actions|`Get-Help ./tools/a01-install-r1/accept6.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a01-install-r1/inputs.py`|第一代试装与回放 · inputs|安装恢复|Python 3|按调用方|`python -B -m ast tools/a01-install-r1/inputs.py`|查上层 / 涉及|高·需专项授权|原位|
|`tools/a01-install-r1/joint.ps1`|第一代试装与回放 · 联验|安装恢复|PS7|Run,Actions|`Get-Help ./tools/a01-install-r1/joint.ps1`|查上层 / 涉及|高·需专项授权|原位|
|`tools/a01-install-r1/local34.ps1`|第一代试装与回放 · local34|安装恢复|PS7|Root,Action|`Get-Help ./tools/a01-install-r1/local34.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a01-install-r1/local5.ps1`|第一代试装与回放 · local5|安装恢复|PS7|Root,Action|`Get-Help ./tools/a01-install-r1/local5.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a01-install-r1/local6.ps1`|第一代试装与回放 · local6|安装恢复|PS7|Root,Action|`Get-Help ./tools/a01-install-r1/local6.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a01-install-r1/matrix.py`|第一代试装与回放 · matrix|安装恢复|Python 3|按调用方|`python -B -m ast tools/a01-install-r1/matrix.py`|查上层 / 涉及|高·需专项授权|原位|
|`tools/a01-install-r1/recover34.py`|第一代试装与回放 · recover34|安装恢复|Python 3|按调用方|`python -B -m ast tools/a01-install-r1/recover34.py`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a01-install-r1/recover5.ps1`|第一代试装与回放 · recover5|安装恢复|PS7|按调用方|`Get-Help ./tools/a01-install-r1/recover5.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a01-install-r1/trial34.ps1`|第一代试装与回放 · trial34|安装恢复|PS7|Run,Actions|`Get-Help ./tools/a01-install-r1/trial34.ps1`|查上层 / 涉及|高·需专项授权|原位|
|`tools/a01-install-r1/web34.ps1`|第一代试装与回放 · web34|安装恢复|PS7|Run,Actions|`Get-Help ./tools/a01-install-r1/web34.ps1`|查上层 / 涉及|高·需专项授权|原位|
|`tools/a01-install-v2/Manage.ps1`|第二代校验安装与恢复 · 操作入口|安装恢复|PS7|Action,Module,Run,MySqlBinaryDirectory|`Get-Help ./tools/a01-install-v2/Manage.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a01-install-v2/Recover6.ps1`|第二代校验安装与恢复 · Recover6|安装恢复|PS7|EnableLocal|`Get-Help ./tools/a01-install-v2/Recover6.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a01-install-v2/Replay.ps1`|第二代校验安装与恢复 · 回放|安装恢复|PS7|Run,Execute|`Get-Help ./tools/a01-install-v2/Replay.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a01-install-v2/TrialNetwork.ps1`|第二代校验安装与恢复 · TrialNetwork|安装恢复|PS7|Pool,Occupied|`Get-Help ./tools/a01-install-v2/TrialNetwork.ps1`|查上层 / 涉及|高·需专项授权|原位|
|`tools/a01-install-v2/build.py`|第二代校验安装与恢复 · 打包|安装恢复|Python 3|manifest,output|`python -B -m ast tools/a01-install-v2/build.py`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a04-delivery/restore.cjs`|交付恢复核对 · restore|安装恢复|Node 24|按调用方|`node --check tools/a04-delivery/restore.cjs`|涉及 / 查上层|高·需专项授权|原位|
|`tools/a04-lab/A04.Lab.csproj`|活动业务联验 · A04.Lab|实验|.NET 10|Release|`dotnet build tools/a04-lab/A04.Lab.csproj -c Release`|涉及 / 查上层|高·需专项授权|原位|
|`tools/a04-lab/Database.ps1`|活动业务联验 · 库操作|实验|PS7|按调用方|`Get-Help ./tools/a04-lab/Database.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a04-lab/Full.ps1`|活动业务联验 · 全量演练|实验|PS7|按调用方|`Get-Help ./tools/a04-lab/Full.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a04-lab/Host.ps1`|活动业务联验 · 宿主|实验|PS7|按调用方|`Get-Help ./tools/a04-lab/Host.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a04-lab/Lab.ps1`|活动业务联验 · 实验入口|实验|PS7|Action|`Get-Help ./tools/a04-lab/Lab.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a04-lab/LogCheck.ps1`|活动业务联验 · LogCheck|实验|PS7|按调用方|`Get-Help ./tools/a04-lab/LogCheck.ps1`|涉及 / 查上层|高·需专项授权|原位|
|`tools/a04-lab/RuntimeChecks.ps1`|活动业务联验 · RuntimeChecks|实验|PS7|按调用方|`Get-Help ./tools/a04-lab/RuntimeChecks.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a04-lab/Test.ps1`|活动业务联验 · 测试|实验|PS7|Mode|`Get-Help ./tools/a04-lab/Test.ps1`|查上层 / 查上层|高·需专项授权|原位|
|`tools/a04-lab/Web.ps1`|活动业务联验 · 页面|实验|PS7|Action|`Get-Help ./tools/a04-lab/Web.ps1`|查上层 / 涉及|高·需专项授权|原位|
|`tools/a04-lab/accept.cjs`|活动业务联验 · 验收|实验|Node 24|按调用方|`node --check tools/a04-lab/accept.cjs`|查上层 / 涉及|高·需专项授权|原位|
|`tools/a04-lab/reconcile.cjs`|活动业务联验 · reconcile|实验|Node 24|按调用方|`node --check tools/a04-lab/reconcile.cjs`|涉及 / 查上层|高·需专项授权|原位|
|`tools/a05browser/Run.ps1`|库存盘点浏览器回归 · 运行|测试|PS7|NewBatch,FormOnly,Joint|`Get-Help ./tools/a05browser/Run.ps1`|无直接证据 / 无直接证据|低·日常|原位|
|`tools/a05browser/stocktake.mjs`|库存盘点浏览器回归 · stocktake|测试|Node 24|按调用方|`node --check tools/a05browser/stocktake.mjs`|无直接证据 / 涉及|中·按环境授权|原位|
|`tools/a05lab/A05Lab.csproj`|库存盘点联验 · A05Lab|实验|.NET 10|Release|`dotnet build tools/a05lab/A05Lab.csproj -c Release`|涉及 / 查上层|高·需专项授权|原位|
|`tools/a05lab/Client.ps1`|库存盘点联验 · 客户端|实验|PS7|按调用方|`Get-Help ./tools/a05lab/Client.ps1`|查上层 / 查上层|高·需专项授权|原位|
|`tools/a05lab/Common.ps1`|库存盘点联验 · Common|实验|PS7|按调用方|`Get-Help ./tools/a05lab/Common.ps1`|查上层 / 涉及|高·需专项授权|原位|
|`tools/a05lab/Database.ps1`|库存盘点联验 · 库操作|实验|PS7|按调用方|`Get-Help ./tools/a05lab/Database.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a05lab/Lab.ps1`|库存盘点联验 · 实验入口|实验|PS7|Action,ApiOnly|`Get-Help ./tools/a05lab/Lab.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a05lab/Serve.ps1`|库存盘点联验 · 启动服务|实验|PS7|按调用方|`Get-Help ./tools/a05lab/Serve.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a05verify/Accept.ps1`|盘点授权及恢复验证 · 验收|测试|PS7|Category,Product,Month|`Get-Help ./tools/a05verify/Accept.ps1`|涉及 / 查上层|高·需专项授权|原位|
|`tools/a05verify/Audit.ps1`|盘点授权及恢复验证 · 审计|测试|PS7|Stage|`Get-Help ./tools/a05verify/Audit.ps1`|涉及 / 查上层|高·需专项授权|原位|
|`tools/a05verify/Joint.ps1`|盘点授权及恢复验证 · 联验|测试|PS7|Phase|`Get-Help ./tools/a05verify/Joint.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a05verify/Recover.ps1`|盘点授权及恢复验证 · 恢复|测试|PS7|VerifyApplication|`Get-Help ./tools/a05verify/Recover.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/a05verify/Restart.ps1`|盘点授权及恢复验证 · 重启|测试|PS7|按调用方|`Get-Help ./tools/a05verify/Restart.ps1`|无直接证据 / 无直接证据|低·日常|原位|
|`tools/a05verify/Revocation.ps1`|盘点授权及恢复验证 · 撤权|测试|PS7|按调用方|`Get-Help ./tools/a05verify/Revocation.ps1`|涉及 / 查上层|高·需专项授权|原位|
|`tools/a05verify/Timeout.ps1`|盘点授权及恢复验证 · 超时|测试|PS7|root,id|`Get-Help ./tools/a05verify/Timeout.ps1`|涉及 / 查上层|高·需专项授权|原位|
|`tools/a05verify/joint.mjs`|盘点授权及恢复验证 · 联验|测试|Node 24|按调用方|`node --check tools/a05verify/joint.mjs`|涉及 / 查上层|高·需专项授权|原位|
|`tools/a05verify/spec.mjs`|盘点授权及恢复验证 · spec|测试|Node 24|按调用方|`node --check tools/a05verify/spec.mjs`|无直接证据 / 无直接证据|低·日常|原位|
|`tools/assert-gate-report.ps1`|校验门禁报告|质量|PS7|按调用方|`Get-Help ./tools/assert-gate-report.ps1`|无直接证据 / 无直接证据|低·日常|转发|
|`tools/build/New-DevSigning.ps1`|构建产物 · 生成外置开发签名|构建|PS7|OutputDirectory|`Get-Help ./tools/build/New-DevSigning.ps1`|无直接证据 / 无直接证据|中·按环境授权|新增|
|`tools/build/outputs.py`|构建产物 · 编译符号预览与回收|构建|Python 3|按调用方|`python -B -m ast tools/build/outputs.py`|无直接证据 / 无直接证据|中·按环境授权|新增|
|`tools/ci-mysql.ps1`|临时实例生命周期|数据库|PS7|Action,WorkingDirectory,BinaryDirectory,Control,Port|`Get-Help ./tools/ci-mysql.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/data01/Data01.csproj`|治理与投影 · Data01|数据|.NET 10|Release|`dotnet build tools/data01/Data01.csproj -c Release`|查上层 / 查上层|高·需专项授权|原位|
|`tools/data01/Data02Proof.ps1`|治理与投影 · Data02Proof|数据|PS7|按调用方|`Get-Help ./tools/data01/Data02Proof.ps1`|涉及 / 查上层|高·需专项授权|原位|
|`tools/data01/browser.cjs`|治理与投影 · 浏览器验收|数据|Node 24|按调用方|`node --check tools/data01/browser.cjs`|查上层 / 涉及|高·需专项授权|原位|
|`tools/data01/checks.cjs`|治理与投影 · checks|数据|Node 24|按调用方|`node --check tools/data01/checks.cjs`|查上层 / 查上层|高·需专项授权|原位|
|`tools/data01/publish.cjs`|治理与投影 · 发布|数据|Node 24|按调用方|`node --check tools/data01/publish.cjs`|涉及 / 查上层|高·需专项授权|原位|
|`tools/data01/run.cjs`|治理与投影 · 运行|数据|Node 24|按调用方|`node --check tools/data01/run.cjs`|涉及 / 涉及|高·需专项授权|原位|
|`tools/dev-split.mjs`|分库投影生成|数据库|Node 24|按调用方|`node --check tools/dev-split.mjs`|涉及 / 查上层|高·需专项授权|原位|
|`tools/development/services.ps1`|隔离进程 · 进程身份及启停管理|开发|PS7|按调用方|`Get-Help ./tools/development/services.ps1`|涉及 / 涉及|高·需专项授权|新增|
|`tools/development/session.ps1`|隔离进程 · 一次性数据库会话|开发|PS7|Verify|`Get-Help ./tools/development/session.ps1`|涉及 / 涉及|高·需专项授权|新增|
|`tools/docker-mysql.ps1`|容器隔离校验|数据库|PS7|按调用方|`Get-Help ./tools/docker-mysql.ps1`|涉及 / 查上层|高·需专项授权|原位|
|`tools/environment/paths.ps1`|路径与配置 · 检出和运行目录解析|环境|PS7|按调用方|`Get-Help ./tools/environment/paths.ps1`|无直接证据 / 无直接证据|低·日常|新增|
|`tools/g1/Accept.ps1`|模拟采集与权限隔离 · 验收|采集|PS7|按调用方|`Get-Help ./tools/g1/Accept.ps1`|查上层 / 查上层|高·需专项授权|原位|
|`tools/g1/AgentProof.ps1`|模拟采集与权限隔离 · AgentProof|采集|PS7|按调用方|`Get-Help ./tools/g1/AgentProof.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/g1/BoundaryProof.ps1`|模拟采集与权限隔离 · BoundaryProof|采集|PS7|按调用方|`Get-Help ./tools/g1/BoundaryProof.ps1`|查上层 / 涉及|高·需专项授权|原位|
|`tools/g1/BrowserProof.ps1`|模拟采集与权限隔离 · BrowserProof|采集|PS7|按调用方|`Get-Help ./tools/g1/BrowserProof.ps1`|查上层 / 涉及|高·需专项授权|原位|
|`tools/g1/Capacity.ps1`|模拟采集与权限隔离 · 容量|采集|PS7|按调用方|`Get-Help ./tools/g1/Capacity.ps1`|查上层 / 涉及|高·需专项授权|原位|
|`tools/g1/FormalFlow.ps1`|模拟采集与权限隔离 · FormalFlow|采集|PS7|按调用方|`Get-Help ./tools/g1/FormalFlow.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/g1/FormalProof.ps1`|模拟采集与权限隔离 · FormalProof|采集|PS7|EnableLocalMock,AgentDirectory,Browser|`Get-Help ./tools/g1/FormalProof.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/g1/FormalRace.ps1`|模拟采集与权限隔离 · FormalRace|采集|PS7|按调用方|`Get-Help ./tools/g1/FormalRace.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/g1/History.ps1`|模拟采集与权限隔离 · 历史检查|采集|PS7|EnableLocalMock|`Get-Help ./tools/g1/History.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/g1/Initialize.ps1`|模拟采集与权限隔离 · 初始化|采集|PS7|Lab,EnableLocalMock,Kit|`Get-Help ./tools/g1/Initialize.ps1`|查上层 / 查上层|高·需专项授权|原位|
|`tools/g1/Instance.ps1`|模拟采集与权限隔离 · 实例|采集|PS7|按调用方|`Get-Help ./tools/g1/Instance.ps1`|查上层 / 查上层|高·需专项授权|原位|
|`tools/g1/Interrupt.ps1`|模拟采集与权限隔离 · 中断|采集|PS7|按调用方|`Get-Help ./tools/g1/Interrupt.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/g1/InterruptProof.ps1`|模拟采集与权限隔离 · InterruptProof|采集|PS7|按调用方|`Get-Help ./tools/g1/InterruptProof.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/g1/LeaseProof.ps1`|模拟采集与权限隔离 · LeaseProof|采集|PS7|按调用方|`Get-Help ./tools/g1/LeaseProof.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/g1/Local.ps1`|模拟采集与权限隔离 · Local|采集|PS7|按调用方|`Get-Help ./tools/g1/Local.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/g1/Proof/Hwjy.G1.Proof.csproj`|模拟采集与权限隔离 · Hwjy.G1.Proof|采集|.NET 10|Release|`dotnet build tools/g1/Proof/Hwjy.G1.Proof.csproj -c Release`|查上层 / 查上层|高·需专项授权|原位|
|`tools/g1/Provision.ps1`|模拟采集与权限隔离 · 准备资源|采集|PS7|按调用方|`Get-Help ./tools/g1/Provision.ps1`|涉及 / 查上层|高·需专项授权|原位|
|`tools/g1/Publish-Agent.ps1`|模拟采集与权限隔离 · Publish-Agent|采集|PS7|OutputDirectory|`Get-Help ./tools/g1/Publish-Agent.ps1`|涉及 / 查上层|高·需专项授权|原位|
|`tools/g1/Recovery.ps1`|模拟采集与权限隔离 · 恢复|采集|PS7|Mode,Label|`Get-Help ./tools/g1/Recovery.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/g1/RecoveryProof.ps1`|模拟采集与权限隔离 · RecoveryProof|采集|PS7|按调用方|`Get-Help ./tools/g1/RecoveryProof.ps1`|查上层 / 涉及|高·需专项授权|原位|
|`tools/g1/RelatedCapacity.ps1`|模拟采集与权限隔离 · RelatedCapacity|采集|PS7|按调用方|`Get-Help ./tools/g1/RelatedCapacity.ps1`|查上层 / 查上层|高·需专项授权|原位|
|`tools/g1/Replica.ps1`|模拟采集与权限隔离 · 副本|采集|PS7|EnableLocalMock,DestinationTag|`Get-Help ./tools/g1/Replica.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/g1/RevokeLabScope.ps1`|模拟采集与权限隔离 · RevokeLabScope|采集|PS7|按调用方|`Get-Help ./tools/g1/RevokeLabScope.ps1`|查上层 / 查上层|高·需专项授权|原位|
|`tools/g1/Run.ps1`|模拟采集与权限隔离 · 运行|采集|PS7|Action,Schedule,Lab,EnableLocalMock,OfflineReference,Kit|`Get-Help ./tools/g1/Run.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/g1/Sandbox.ps1`|模拟采集与权限隔离 · 沙箱|采集|PS7|Action,Capacity,EnableLocalMock|`Get-Help ./tools/g1/Sandbox.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/g1/Serve.ps1`|模拟采集与权限隔离 · 启动服务|采集|PS7|按调用方|`Get-Help ./tools/g1/Serve.ps1`|查上层 / 涉及|高·需专项授权|原位|
|`tools/g1/Test.ps1`|模拟采集与权限隔离 · 测试|采集|PS7|按调用方|`Get-Help ./tools/g1/Test.ps1`|涉及 / 查上层|高·需专项授权|原位|
|`tools/g1/Verify-Kit.ps1`|模拟采集与权限隔离 · Verify-Kit|采集|PS7|Kit|`Get-Help ./tools/g1/Verify-Kit.ps1`|查上层 / 查上层|高·需专项授权|原位|
|`tools/g1/browser.cjs`|模拟采集与权限隔离 · 浏览器验收|采集|Node 24|按调用方|`node --check tools/g1/browser.cjs`|查上层 / 涉及|高·需专项授权|原位|
|`tools/g1/center.cjs`|模拟采集与权限隔离 · center|采集|Node 24|按调用方|`node --check tools/g1/center.cjs`|查上层 / 查上层|高·需专项授权|原位|
|`tools/g1/ready-browser.cjs`|模拟采集与权限隔离 · ready-browser|采集|Node 24|按调用方|`node --check tools/g1/ready-browser.cjs`|查上层 / 涉及|高·需专项授权|原位|
|`tools/g2-instance.ps1`|消息验收实例|质量|PS7|按调用方|`Get-Help ./tools/g2-instance.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/hwjy.ps1`|工程统一入口|开发|PS7|Command,Target,Mode,RuntimeRoot,Base,WhatIf,ConfirmClean,DatabaseArgs|`Get-Help ./tools/hwjy.ps1`|涉及 / 涉及|高·需专项授权|新增|
|`tools/int/Sessions.ps1`|跨模块会话联验 · 会话|测试|PS7|Module|`Get-Help ./tools/int/Sessions.ps1`|无直接证据 / 涉及|中·按环境授权|原位|
|`tools/int/Verify.ps1`|跨模块会话联验 · 核验|测试|PS7|MySqlBinaryDirectory,MySqlWorkingDirectory|`Get-Help ./tools/int/Verify.ps1`|涉及 / 查上层|高·需专项授权|原位|
|`tools/int/Web.ps1`|跨模块会话联验 · 页面|测试|PS7|Module,Joint,Stage|`Get-Help ./tools/int/Web.ps1`|无直接证据 / 涉及|中·按环境授权|原位|
|`tools/int/sessions.cjs`|跨模块会话联验 · 会话|测试|Node 24|按调用方|`node --check tools/int/sessions.cjs`|无直接证据 / 涉及|中·按环境授权|原位|
|`tools/m02lab/API.cjs`|营销联验 · API|实验|Node 24|按调用方|`node --check tools/m02lab/API.cjs`|查上层 / 涉及|高·需专项授权|原位|
|`tools/m02lab/App.ps1`|营销联验 · App|实验|PS7|按调用方|`Get-Help ./tools/m02lab/App.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/m02lab/ClosedCheck.ps1`|营销联验 · ClosedCheck|实验|PS7|EnableLocal|`Get-Help ./tools/m02lab/ClosedCheck.ps1`|查上层 / 涉及|高·需专项授权|原位|
|`tools/m02lab/Host.ps1`|营销联验 · 宿主|实验|PS7|按调用方|`Get-Help ./tools/m02lab/Host.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/m02lab/Lab.ps1`|营销联验 · 实验入口|实验|PS7|Action,EnableLocal|`Get-Help ./tools/m02lab/Lab.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/m02lab/M02Lab.csproj`|营销联验 · M02Lab|实验|.NET 10|Release|`dotnet build tools/m02lab/M02Lab.csproj -c Release`|涉及 / 查上层|高·需专项授权|原位|
|`tools/m02lab/Probe.ps1`|营销联验 · Probe|实验|PS7|按调用方|`Get-Help ./tools/m02lab/Probe.ps1`|查上层 / 涉及|高·需专项授权|原位|
|`tools/m02lab/Realtime.ps1`|营销联验 · Realtime|实验|PS7|EnableLocal|`Get-Help ./tools/m02lab/Realtime.ps1`|查上层 / 涉及|高·需专项授权|原位|
|`tools/m02lab/Web.ps1`|营销联验 · 页面|实验|PS7|Stop,EnableLocal|`Get-Help ./tools/m02lab/Web.ps1`|查上层 / 涉及|高·需专项授权|原位|
|`tools/m02lab/browser.cjs`|营销联验 · 浏览器验收|实验|Node 24|按调用方|`node --check tools/m02lab/browser.cjs`|查上层 / 涉及|高·需专项授权|原位|
|`tools/m02lab/continuity.cjs`|营销联验 · continuity|实验|Node 24|按调用方|`node --check tools/m02lab/continuity.cjs`|查上层 / 查上层|高·需专项授权|原位|
|`tools/m02lab/contract.cjs`|营销联验 · contract|实验|Node 24|按调用方|`node --check tools/m02lab/contract.cjs`|查上层 / 查上层|高·需专项授权|原位|
|`tools/mkt02/Mkt02.csproj`|营销活动与权益夹具 · Mkt02|实验|.NET 10|Release|`dotnet build tools/mkt02/Mkt02.csproj -c Release`|查上层 / 查上层|高·需专项授权|原位|
|`tools/mkt02/api.cjs`|营销活动与权益夹具 · api|实验|Node 24|按调用方|`node --check tools/mkt02/api.cjs`|查上层 / 涉及|高·需专项授权|原位|
|`tools/mkt02/browser.cjs`|营销活动与权益夹具 · 浏览器验收|实验|Node 24|按调用方|`node --check tools/mkt02/browser.cjs`|查上层 / 涉及|高·需专项授权|原位|
|`tools/ndproduct/Faults/Faults.csproj`|商品采集与映射 · Faults|数据|.NET 10|Release|`dotnet build tools/ndproduct/Faults/Faults.csproj -c Release`|查上层 / 查上层|高·需专项授权|原位|
|`tools/ndproduct/Faults/half.py`|商品采集与映射 · half|数据|Python 3|按调用方|`python -B -m ast tools/ndproduct/Faults/half.py`|涉及 / 查上层|高·需专项授权|原位|
|`tools/ndproduct/Faults/run.ps1`|商品采集与映射 · 运行|数据|PS7|按调用方|`Get-Help ./tools/ndproduct/Faults/run.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/ndproduct/Intake/Intake.csproj`|商品采集与映射 · Intake|数据|.NET 10|Release|`dotnet build tools/ndproduct/Intake/Intake.csproj -c Release`|查上层 / 查上层|高·需专项授权|原位|
|`tools/ndproduct/browser.cjs`|商品采集与映射 · 浏览器验收|数据|Node 24|按调用方|`node --check tools/ndproduct/browser.cjs`|查上层 / 涉及|高·需专项授权|原位|
|`tools/ndproduct/capture.py`|商品采集与映射 · capture|数据|Python 3|按调用方|`python -B -m ast tools/ndproduct/capture.py`|查上层 / 查上层|高·需专项授权|原位|
|`tools/ndproduct/migrate.ps1`|商品采集与映射 · migrate|数据|PS7|Rehearse,ResumeG2,V210|`Get-Help ./tools/ndproduct/migrate.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/ndproduct/ods-schema.ps1`|商品采集与映射 · ods-schema|数据|PS7|按调用方|`Get-Help ./tools/ndproduct/ods-schema.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/ndproduct/ods.ps1`|商品采集与映射 · ods|数据|PS7|按调用方|`Get-Help ./tools/ndproduct/ods.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/ndproduct/publish.py`|商品采集与映射 · 发布|数据|Python 3|按调用方|`python -B -m ast tools/ndproduct/publish.py`|涉及 / 查上层|高·需专项授权|原位|
|`tools/ndproduct/refresh.ps1`|商品采集与映射 · refresh|数据|PS7|按调用方|`Get-Help ./tools/ndproduct/refresh.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/package-pub01.ps1`|试装打包|部署|PS7|Destination|`Get-Help ./tools/package-pub01.ps1`|涉及 / 查上层|高·需专项授权|原位|
|`tools/pub01-browser.cjs`|目录浏览器回归|质量|Node 24|按调用方|`node --check tools/pub01-browser.cjs`|涉及 / 涉及|高·需专项授权|原位|
|`tools/pub01-ledger.cjs`|目录联验账本|质量|Node 24|按调用方|`node --check tools/pub01-ledger.cjs`|涉及 / 涉及|高·需专项授权|原位|
|`tools/quality-gate-plan.ps1`|按差异选择门禁范围|质量|PS7|EventName,EventPath,RepositoryRoot,PSScriptRoot,LibraryOnly|`Get-Help ./tools/quality-gate-plan.ps1`|无直接证据 / 涉及|中·按环境授权|转发|
|`tools/quality/assert-gate-report.ps1`|门禁与规则 · 校验门禁报告|质量|PS7|Path,Mode,TestExitCode|`Get-Help ./tools/quality/assert-gate-report.ps1`|无直接证据 / 无直接证据|低·日常|新增|
|`tools/quality/engineering.py`|门禁与规则 · 变更与工程规范检查|质量|Python 3.12+|--base、--integration、--list-trx|`python -B -m ast tools/quality/engineering.py`|无直接证据 / 无直接证据|低·日常|新增|
|`tools/quality/run-dependency-audit.ps1`|门禁与规则 · 审计依赖|质量|PS7|按调用方|`Get-Help ./tools/quality/run-dependency-audit.ps1`|无直接证据 / 涉及|中·按环境授权|新增|
|`tools/quality/test-gate-report.ps1`|门禁与规则 · 报告解析器正反例|质量|PS7|按调用方|`Get-Help ./tools/quality/test-gate-report.ps1`|无直接证据 / 无直接证据|低·日常|新增|
|`tools/quality/test_engineering.py`|门禁与规则 · 工程及清理反例|质量|Python 3|按调用方|`python -B -m ast tools/quality/test_engineering.py`|无直接证据 / 无直接证据|低·日常|新增|
|`tools/run-dependency-audit.ps1`|审计依赖|质量|PS7|按调用方|`Get-Help ./tools/run-dependency-audit.ps1`|无直接证据 / 涉及|中·按环境授权|转发|
|`tools/run-g2-verification.ps1`|消息事务验收|质量|PS7|Full|`Get-Help ./tools/run-g2-verification.ps1`|涉及 / 查上层|高·需专项授权|原位|
|`tools/run-mysql-acceptance.ps1`|隔离数据库门禁|数据库|PS7|DockerMySql,NoRestore,MySqlBinaryDirectory,MySqlWorkingDirectory,G1OfflineReference|`Get-Help ./tools/run-mysql-acceptance.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/run-p0-gate.ps1`|后端门禁|质量|PS7|Mode,NoRestore,DockerMySql,G2Managed,ManagedMySql,MySqlBinaryDirectory,MySqlWorkingDirectory,G1OfflineReference|`Get-Help ./tools/run-p0-gate.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/run-quality-gate.ps1`|前后端质量门禁|质量|PS7|Mode,NoRestore,Scope,DockerMySql,G2Managed,G1OfflineReference,MySqlBinaryDirectory,MySqlWorkingDirectory|`Get-Help ./tools/run-quality-gate.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/start-dev.ps1`|开发宿主和后台进程|开发|PS7|Worker|`Get-Help ./tools/start-dev.ps1`|涉及 / 涉及|高·需专项授权|原位|
|`tools/test-gate-report.ps1`|报告解析器正反例|质量|PS7|按调用方|`Get-Help ./tools/test-gate-report.ps1`|无直接证据 / 无直接证据|低·日常|转发|
|`tools/test-mysql-isolation.ps1`|实例隔离验证|数据库|PS7|MySqlBinaryDirectory,EvidenceDirectory|`Get-Help ./tools/test-mysql-isolation.ps1`|涉及 / 查上层|高·需专项授权|原位|
|`tools/test-quality-gate-plan.ps1`|路由正反例|质量|PS7|RepositoryRoot,Arguments|`Get-Help ./tools/test-quality-gate-plan.ps1`|无直接证据 / 无直接证据|中·按环境授权|转发|
|`tools/testing/browser.cjs`|统一调度 · 浏览器验收|测试|Node 24|按调用方|`node --check tools/testing/browser.cjs`|无直接证据 / 涉及|中·按环境授权|新增|
|`tools/testing/suites.ps1`|统一调度 · 分范围执行与结果汇总|测试|PS7|按调用方|`Get-Help ./tools/testing/suites.ps1`|涉及 / 涉及|高·需专项授权|新增|
|`tools/testing/test-paths.ps1`|统一调度 · 路径与结果校验反例|测试|PS7|按调用方|`Get-Help ./tools/testing/test-paths.ps1`|无直接证据 / 无直接证据|低·日常|新增|
|`tools/testing/test-services.ps1`|统一调度 · 服务启停及误停保护验证|测试|PS7|按调用方|`Get-Help ./tools/testing/test-services.ps1`|涉及 / 涉及|高·需专项授权|新增|

## 保留与迁移

build 负责签名和产物，environment 处理路径，development 管理进程，testing 运行测试，quality 实现路由、工程检查、报告和审计，db 管理数据库。顶层保留兼容入口。依赖项目引用、发布清单、容器或专属身份的工具维持原位。

- Hwjy.G2、Nanda.Segments、data01、m02lab 的 SQL 受摘要保护。AdminCore.P0.Release 仍由解决方案构建。
- Mkt05/lab.py 仅限历史 V2.10 R1 固定检出、标签和专用私有目录。data01/Data02Proof.ps1 仅限原 Data02 并行 R1 合成环境。两者均冻结，禁止移植到日常环境或为重跑重建原树。
- g1 的离线 Gate 只接受该实例预置的身份及核准摘要的 Compose 描述，缺失时拒绝。旧安装、恢复、采集、故障和浏览器演练仍需独立授权。
