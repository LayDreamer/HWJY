# 数据库增量开发规范

先确认目标库、批准范围、模块、历史版本、前置条件和并行分支。在仓库根执行 `pwsh -File tools/database.ps1 list` 和 `validate`。按[操作手册](OPERATIONS.md)准备环境。

## 文件与登记

- 优先复用 platform、product、collection、governance、channel、inventory、marketing、membership、traceability、messaging、integration。新增模块名先评审并扩展 `tools/db/catalog.py` 的 MODULES。不能新建任务号目录。
- 版本为八位有效日期、点、三位顺序号，命名为 `VYYYYMMDD.NNN_英文小写描述.up.sql`，退回和核对后缀使用 `.down.sql`、`.check.sql`。描述也是受控表名，可含数字及下划线。以 profile 为执行范围，新增版本必须严格递增，依赖直接前版。冲突时只重新生成未执行且未发布的分支增量。已执行冲突保留原件，隔离并交 DBA 评估。
- 用 `new` 一次生成三个 SQL 和一个版本描述。后者位于 `mysql/manifests/<profile>`，包括环境、库、模块、任务、版本、前驱、风险、空表策略和三个原始字节摘要。每个描述显式选定唯一三件套。工具只从登记构建执行链，遍历 SQL 只用于发现违规文件。
- 正向进入 `mysql/migrations/<模块>/<profile>` 或 `mysql/experiments/additions/<模块>/<profile>`，退回和核对分别进入同层级的 rollback、verification。已固定输入按 history.json 精确映射。版本号、依赖、原始字节、BOM、换行和校验值均不可重写。旧版同名文件、SQLite 清理和工具夹具只在登记的路径及摘要匹配时保留。
- 新文件按 UTF-8 无 BOM、LF 写入。中文文件头说明用途、任务、版本、目标、前置、数据影响、执行、验证与退回。禁止敏感配置、真实业务种子和运行态导出。提交前人工复核差异、场景权限和数据来源。

## 可用范围

```powershell
pwsh -File tools/database.ps1 new -Profile main -Module product -Version 20270101.001 -Name product_tag -Task PRODUCT-TAG
pwsh -File tools/database.ps1 validate
python -B tools/db/test_catalog.py
```

上例会在工作区登记一个独立新表。自动通道只支持单条 InnoDB 建表、id BIGINT 主键和可选的 BIGINT、INT、DATETIME、VARCHAR 普通列。它验证表存在及主键，业务列、索引、约束和具体数据口径另加专项测试。只在新增、尚未执行的草稿中扩展字段并复核。计算新草稿摘要使用 `(Get-FileHash -Algorithm SHA256 -LiteralPath $file).Hash.ToLowerInvariant()`，只将审阅过的新值填入对应描述的 hashes。禁止借此修订旧摘要。默认基础发布链禁止追加。

其他结构或数据迁移需评审专用契约、前置检查、执行权限和补偿逻辑，并为编译器与执行器增加对应正反例后才可放行，不能通过拼接 SQL、临时关闭检查、伪装成注释或滥用 IF EXISTS/IF NOT EXISTS 实施。新增实验不得顺带进入主库或发布链。凡是 DROP TABLE/COLUMN、TRUNCATE、无条件 DELETE、大范围 UPDATE、类型缩小、唯一性调整、长锁 DDL 和破坏性回退均为高风险。只有受控空表退回可使用生成的 DROP，涉及数据的回退由专用方案审批。

## 门禁和验收

BLOCK 表示停止，包括异常路径、目录、凭据特征、摘要、清单、版本、前置、跨库、未登记 SQL 和不支持的语句。REVIEW 表示高风险人工复核，写入须明确确认。PASS 仅说明当前检查通过。仓库 HEAD 的增量文件在本地比较，分支整合前还要与目标分支检查冲突及已执行清单，不能用新提交替换已发布基线。

执行[操作手册](OPERATIONS.md)中的空库、旧版升级、样例保留、重复、并发、失败阻断、退回和恢复测试。随后运行 `pwsh -NoProfile -File tools/run-quality-gate.ps1 -Mode Full`，并单跑涉及的业务或管道验收。报告中注明实例身份、范围、脚本摘要、权限、未验证事项及资源回收结果。更新总导航和路径表。

## 同名对象与迁移历史

生成和校验都按选定 profile 的完整前驱链检查持久表与视图。两个独立实例可能都叫 `admincore_host`，不能跨环境混用登记。固定历史脚本按原始摘要锁定，实际对象在 `tools/db/catalog.py` 的 `_PERSISTENT` 中逐脚本登记。统一按 Windows 环境忽略大小写，去除成对反引号，禁止跨库限定名。一次迁移可登记多张表，纯索引或数据修正显式登记为空。存储过程不占用表名，已撤销的临时表不计入持久对象。

新增历史来源或特殊 DDL 须人工核实完整 SQL、目标库、动态语句以及最终表与视图，再登记并与隔离实库核对。未知脚本阻断。不能从清单标题推测表名。自助增量由严格的单表 DDL 校验绑定描述中的名称。发现重名先核对目标与业务归属，禁止为绕过检查重命名历史表。

受保护范围包括正向 SQL、退回 SQL、核对 SQL 和登记 JSON。工作区与 HEAD、候选 HEAD 与可信目标树分别比较原始 Git 对象。仅允许已锁定的原路径向登记新位置原样移动。同步更新 JSON 摘要、删后重建或改版本号都不能替代历史。分支上已经执行但尚未进入目标分支的迁移无法从目标树推断，须提交执行记录、原始文件摘要和实例范围，由 DBA 与模块负责人单独核准，未完成核准不得整合。
