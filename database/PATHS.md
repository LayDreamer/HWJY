# 数据库路径对照

路径相对仓库根目录。所有 SQL 和原清单保持原字节。映射表示旧包可使用历史输入导出，旧版固定摘要入口保留。独立工具夹具保持原位。主库、日志和专用试验的目标名称按实际入口确认，不能串联执行。

|原路径|现路径|用途与模块|适用库|兼容及原因|
|---|---|---|---|---|
|`database/README.md`|`database/README.md`|数据库总导航（integration）|全库|原位更新|
|`database/code-trace/001.down.sql`|`database/mysql/experiments/traceability/001.down.sql`|码及追溯 · 回退（traceability）|ct_main|映射，业务归类|
|`database/code-trace/001.up.sql`|`database/mysql/experiments/traceability/001.up.sql`|码及追溯 · 正向（traceability）|ct_main|映射，业务归类|
|`database/code-trace/candidate.json`|`database/mysql/experiments/traceability/candidate.json`|码及追溯 · 清单（traceability）|ct_main|映射，业务归类|
|`database/code-trace/lab.sql`|`database/mysql/experiments/traceability/lab.sql`|码及追溯 · 样例（traceability）|ct_main|映射，业务归类|
|`database/i01-a03.json`|`database/i01-a03.json`|联验与导航 · 清单（integration）|ct_main|原位，固定输入|
|`database/i01-a04.json`|`database/i01-a04.json`|联验与导航 · 清单（integration）|hwjy_a04_main|原位，固定输入|
|`database/i01-a05.json`|`database/i01-a05.json`|联验与导航 · 清单（integration）|admincore_host|原位，固定输入|
|`database/i01-a06.json`|`database/i01-a06.json`|联验与导航 · 清单（integration）|hwjy_m02_main|原位，固定输入|
|`database/i01-channel.json`|`database/i01-channel.json`|联验与导航 · 清单（integration）|admincore_host|原位，固定输入|
|`database/maintenance/20261102_retired_menus.mysql.sql`|`database/maintenance/20261102_retired_menus.mysql.sql`|旧菜单 · 手工维护（platform）|admincore_host|原位，固定输入|
|`database/maintenance/20261102_retired_menus.rollback.mysql.sql`|`database/maintenance/20261102_retired_menus.rollback.mysql.sql`|旧菜单 · 回退（platform）|admincore_host|原位，固定输入|
|`database/maintenance/README.md`|`database/maintenance/README.md`|旧菜单 · 说明（platform）|admincore_host|保留说明|
|`database/migrations/P0_001_AdminCoreCleanup.sql`|`database/maintenance/sqlite/P0_001_AdminCoreCleanup.sql`|历史权限及菜单清理 · 手工维护（SQLite）|SQLite|映射，业务归类|
|`database/migrations/P0_001_AdminCoreCleanup_Rollback.sql`|`database/maintenance/sqlite/P0_001_AdminCoreCleanup_Rollback.sql`|历史权限及菜单清理 · 回退（SQLite）|SQLite|映射，业务归类|
|`database/migrations/P0_001_AdminCoreCleanup_待删除清单.md`|`database/maintenance/sqlite/P0_001_AdminCoreCleanup_待删除清单.md`|历史权限及菜单清理 · 说明（SQLite）|SQLite|保留说明|
|`database/migrations/P0_003_RemoveDeadPermissionApi.sql`|`database/maintenance/sqlite/P0_003_RemoveDeadPermissionApi.sql`|历史权限及菜单清理 · 手工维护（SQLite）|SQLite|映射，业务归类|
|`database/migrations/P0_003_RemoveDeadPermissionApi_Rollback.sql`|`database/maintenance/sqlite/P0_003_RemoveDeadPermissionApi_Rollback.sql`|历史权限及菜单清理 · 回退（SQLite）|SQLite|映射，业务归类|
|`database/migrations/P0_004_RemoveReinsertedDeadPermissionApi.sql`|`database/maintenance/sqlite/P0_004_RemoveReinsertedDeadPermissionApi.sql`|历史权限及菜单清理 · 手工维护（SQLite）|SQLite|映射，业务归类|
|`database/migrations/P0_004_RemoveReinsertedDeadPermissionApi_Rollback.sql`|`database/maintenance/sqlite/P0_004_RemoveReinsertedDeadPermissionApi_Rollback.sql`|历史权限及菜单清理 · 回退（SQLite）|SQLite|映射，业务归类|
|`database/mysql/a04-main.json`|`database/mysql/a04-main.json`|按库登记 · 清单（integration）|hwjy_a04_main|原位，固定输入|
|`database/mysql/a04/unit.down.sql`|`database/mysql/experiments/product/units/unit.down.sql`|商品单位审核与换算 · 回退（product/units）|hwjy_a04_main|映射，业务归类|
|`database/mysql/a04/unit.sql`|`database/mysql/experiments/product/units/unit.sql`|商品单位审核与换算 · 正向（product/units）|hwjy_a04_main|映射，业务归类|
|`database/mysql/a05-local/main.json`|`database/mysql/experiments/inventory/main.json`|库存盘点 · 清单（inventory）|admincore_host|映射，业务归类|
|`database/mysql/a05-local/stocktake.down.sql`|`database/mysql/experiments/inventory/stocktake.down.sql`|库存盘点 · 回退（inventory）|admincore_host|映射，业务归类|
|`database/mysql/a05-local/stocktake.sql`|`database/mysql/experiments/inventory/stocktake.sql`|库存盘点 · 正向（inventory）|admincore_host|映射，业务归类|
|`database/mysql/baseline/V20260916.002_platform_baseline.sql`|`database/mysql/baseline/V20260916.002_platform_baseline.sql`|平台基础表 · 正向（platform）|P0 独立验收库|原位，固定输入|
|`database/mysql/bootstrap/V20260916.001_bootstrap.sql`|`database/mysql/bootstrap/V20260916.001_bootstrap.sql`|迁移历史与发布元数据 · 正向（platform）|各 P0 链所在库|原位，固定输入|
|`database/mysql/channel-local/channel.down.sql`|`database/mysql/experiments/channel/channel.down.sql`|渠道合成主数据 · 回退（channel）|admincore_host|映射，业务归类|
|`database/mysql/channel-local/channel.sql`|`database/mysql/experiments/channel/channel.sql`|渠道合成主数据 · 正向（channel）|admincore_host|映射，业务归类|
|`database/mysql/collect02/main.down.sql`|`database/mysql/experiments/collection/connectors/main.down.sql`|分段采集 · 回退（collection/connectors）|collect02_main|映射，业务归类|
|`database/mysql/collect02/main.up.sql`|`database/mysql/experiments/collection/connectors/main.up.sql`|分段采集 · 正向（collection/connectors）|collect02_main|映射，业务归类|
|`database/mysql/collect02/ods.down.sql`|`database/mysql/experiments/collection/connectors/ods.down.sql`|分段采集 · 回退（collection/connectors）|hwjy_g103_ods|映射，业务归类|
|`database/mysql/collect02/ods.up.sql`|`database/mysql/experiments/collection/connectors/ods.up.sql`|分段采集 · 正向（collection/connectors）|hwjy_g103_ods|映射，业务归类|
|`database/mysql/data01/candidate.sql`|`database/mysql/experiments/governance/mapping/candidate.sql`|治理映射、审核及事实 · 正向（governance/mapping）|data01_main|映射，业务归类|
|`database/mysql/data01/down.sql`|`database/mysql/experiments/governance/mapping/down.sql`|治理映射、审核及事实 · 回退（governance/mapping）|data01_main|映射，业务归类|
|`database/mysql/data02/20261231.902.check.sql`|`database/mysql/experiments/collection/scheduler/20261231.902.check.sql`|周期调度唯一约束 · 核对（collection/scheduler）|hwjy_g1_main|映射，业务归类|
|`database/mysql/data02/20261231.902.down.sql`|`database/mysql/experiments/collection/scheduler/20261231.902.down.sql`|周期调度唯一约束 · 回退（collection/scheduler）|hwjy_g1_main|映射，业务归类|
|`database/mysql/data02/20261231.902.up.sql`|`database/mysql/experiments/collection/scheduler/20261231.902.up.sql`|周期调度唯一约束 · 正向（collection/scheduler）|hwjy_g1_main|映射，业务归类|
|`database/mysql/dev-log.json`|`database/mysql/dev-log.json`|按库登记 · 清单（integration）|admincore_log / 专用日志库|原位，固定输入|
|`database/mysql/dev-main.json`|`database/mysql/dev-main.json`|按库登记 · 清单（integration）|admincore_host|原位，固定输入|
|`database/mysql/dev/category.down.sql`|`database/mysql/dev/category.down.sql`|商品分类 · 回退（product）|admincore_host|原位，固定输入|
|`database/mysql/dev/category.sql`|`database/mysql/dev/category.sql`|商品分类 · 正向（product）|admincore_host|原位，固定输入|
|`database/mysql/dev/log.down.sql`|`database/mysql/dev/log.down.sql`|日志 · 回退（platform）|admincore_log / 专用日志库|原位，固定输入|
|`database/mysql/dev/log.sql`|`database/mysql/dev/log.sql`|日志 · 正向（platform）|admincore_log / 专用日志库|原位，固定输入|
|`database/mysql/dev/main.down.sql`|`database/mysql/dev/main.down.sql`|主库 · 回退（platform）|admincore_host|原位，固定输入|
|`database/mysql/dev/main.sql`|`database/mysql/dev/main.sql`|主库 · 正向（platform）|admincore_host|原位，固定输入|
|`database/mysql/dev/pub01.down.sql`|`database/mysql/dev/pub01.down.sql`|目录与权限 · 回退（product）|admincore_host|原位，固定输入|
|`database/mysql/dev/pub01.sql`|`database/mysql/dev/pub01.sql`|目录与权限 · 正向（product）|admincore_host|原位，固定输入|
|`database/mysql/g1-local/001.main.down.sql`|`database/mysql/experiments/collection/access/001.main.down.sql`|采集及隔离映射 · 回退 the（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/001.main.sql`|`database/mysql/experiments/collection/access/001.main.sql`|采集及隔离映射 · 正向 pub_worker_lease（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/001.ods.down.sql`|`database/mysql/experiments/collection/access/001.ods.down.sql`|采集及隔离映射 · 回退 ods_observation（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g1-local/001.ods.sql`|`database/mysql/experiments/collection/access/001.ods.sql`|采集及隔离映射 · 正向 int_source_object（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g1-local/002.main.down.sql`|`database/mysql/experiments/collection/access/002.main.down.sql`|采集及隔离映射 · 回退 std_projection_applied（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/002.main.sql`|`database/mysql/experiments/collection/access/002.main.sql`|采集及隔离映射 · 正向 std_projection_applied（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/002.ods.down.sql`|`database/mysql/experiments/collection/access/002.ods.down.sql`|采集及隔离映射 · 回退 int_projection_work（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g1-local/002.ods.sql`|`database/mysql/experiments/collection/access/002.ods.sql`|采集及隔离映射 · 正向 int_projection_work（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g1-local/003.main.down.sql`|`database/mysql/experiments/collection/access/003.main.down.sql`|采集及隔离映射 · 回退 base_api（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/003.main.sql`|`database/mysql/experiments/collection/access/003.main.sql`|采集及隔离映射 · 正向 base_api（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/004.main.down.sql`|`database/mysql/experiments/collection/access/004.main.down.sql`|采集及隔离映射 · 回退 nd_rollback_guard（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/004.main.sql`|`database/mysql/experiments/collection/access/004.main.sql`|采集及隔离映射 · 正向 std_nd_fact（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/004.ods.down.sql`|`database/mysql/experiments/collection/access/004.ods.down.sql`|采集及隔离映射 · 回退（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g1-local/004.ods.sql`|`database/mysql/experiments/collection/access/004.ods.sql`|采集及隔离映射 · 正向（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g1-local/005.main.down.sql`|`database/mysql/experiments/collection/access/005.main.down.sql`|采集及隔离映射 · 回退 r1_empty_guard（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/005.main.sql`|`database/mysql/experiments/collection/access/005.main.sql`|采集及隔离映射 · 正向 mdm_nd_link（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/005.ods.down.sql`|`database/mysql/experiments/collection/access/005.ods.down.sql`|采集及隔离映射 · 回退 int_run（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g1-local/005.ods.sql`|`database/mysql/experiments/collection/access/005.ods.sql`|采集及隔离映射 · 正向 int_nd_guard（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g1-local/006.main.down.sql`|`database/mysql/experiments/collection/access/006.main.down.sql`|采集及隔离映射 · 回退 r1_slice_guard（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/006.main.sql`|`database/mysql/experiments/collection/access/006.main.sql`|采集及隔离映射 · 正向 std_nd_slice（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/006.ods.down.sql`|`database/mysql/experiments/collection/access/006.ods.down.sql`|采集及隔离映射 · 回退 int_run（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g1-local/006.ods.sql`|`database/mysql/experiments/collection/access/006.ods.sql`|采集及隔离映射 · 正向 int_run（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g1-local/007.main.down.sql`|`database/mysql/experiments/collection/access/007.main.down.sql`|采集及隔离映射 · 回退 r2_guard（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/007.main.sql`|`database/mysql/experiments/collection/access/007.main.sql`|采集及隔离映射 · 正向 mdm_nd_effect（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/007.ods.down.sql`|`database/mysql/experiments/collection/access/007.ods.down.sql`|采集及隔离映射 · 回退 nd_unused（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g1-local/007.ods.sql`|`database/mysql/experiments/collection/access/007.ods.sql`|采集及隔离映射 · 正向 int_nd_floor（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g1-local/008.main.down.sql`|`database/mysql/experiments/collection/access/008.main.down.sql`|采集及隔离映射 · 回退 r2_audit_guard（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/008.main.sql`|`database/mysql/experiments/collection/access/008.main.sql`|采集及隔离映射 · 正向 int_nd_policy_log（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/history.fixture.sql`|`database/mysql/experiments/collection/access/history.fixture.sql`|采集及隔离映射 · 样例 digits（collection/access）|hwjy_nd_history（合成）|映射，业务归类|
|`database/mysql/g1-local/history.sql`|`database/mysql/experiments/collection/access/history.sql`|采集及隔离映射 · 合成源结构 Company（collection/access）|hwjy_nd_history（合成）|映射，业务归类|
|`database/mysql/g1-local/lab-synthetic.sql`|`database/mysql/experiments/collection/access/lab-synthetic.sql`|采集及隔离映射 · 样例 Product（collection/access）|合成源库|映射，业务归类|
|`database/mysql/g1-local/main.initial.json`|`database/mysql/experiments/collection/access/main.initial.json`|采集及隔离映射 · 清单（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/main.json`|`database/mysql/experiments/collection/access/main.json`|采集及隔离映射 · 清单（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/main.v2.json`|`database/mysql/experiments/collection/access/main.v2.json`|采集及隔离映射 · 清单（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/main.v3.json`|`database/mysql/experiments/collection/access/main.v3.json`|采集及隔离映射 · 清单（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/main.v4.json`|`database/mysql/experiments/collection/access/main.v4.json`|采集及隔离映射 · 清单（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/main.v5.json`|`database/mysql/experiments/collection/access/main.v5.json`|采集及隔离映射 · 清单（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/main.v6.json`|`database/mysql/experiments/collection/access/main.v6.json`|采集及隔离映射 · 清单（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/main.v7.json`|`database/mysql/experiments/collection/access/main.v7.json`|采集及隔离映射 · 清单（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/mirror.sql`|`database/mysql/experiments/collection/access/mirror.sql`|采集及隔离映射 · 样例 Company（collection/access）|合成源库|映射，业务归类|
|`database/mysql/g1-local/ods.initial.json`|`database/mysql/experiments/collection/access/ods.initial.json`|采集及隔离映射 · 清单（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g1-local/ods.json`|`database/mysql/experiments/collection/access/ods.json`|采集及隔离映射 · 清单（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g1-local/ods.v3.json`|`database/mysql/experiments/collection/access/ods.v3.json`|采集及隔离映射 · 清单（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g1-local/ods.v4.json`|`database/mysql/experiments/collection/access/ods.v4.json`|采集及隔离映射 · 清单（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g1-local/ods.v5.json`|`database/mysql/experiments/collection/access/ods.v5.json`|采集及隔离映射 · 清单（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g1-local/ods.v6.json`|`database/mysql/experiments/collection/access/ods.v6.json`|采集及隔离映射 · 清单（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g1-local/sandbox.sql`|`database/mysql/experiments/collection/access/sandbox.sql`|采集及隔离映射 · 样例 Company（collection/access）|合成源库|映射，业务归类|
|`database/mysql/g1-local/verify.main.sql`|`database/mysql/experiments/collection/access/verify.main.sql`|采集及隔离映射 · 核对 information_schema（collection/access）|hwjy_g1_main|映射，业务归类|
|`database/mysql/g1-local/verify.ods.sql`|`database/mysql/experiments/collection/access/verify.ods.sql`|采集及隔离映射 · 核对 information_schema（collection/access）|hwjy_g1_capture|映射，业务归类|
|`database/mysql/g2-main.json`|`database/mysql/g2-main.json`|按库登记 · 清单（integration）|hwjy_g2_test|原位，固定输入|
|`database/mysql/g2/messages.down.sql`|`database/mysql/experiments/messaging/messages.down.sql`|可靠消息 · 回退（messaging）|hwjy_g2_test|映射，业务归类|
|`database/mysql/g2/messages.sql`|`database/mysql/experiments/messaging/messages.sql`|可靠消息 · 正向（messaging）|hwjy_g2_test|映射，业务归类|
|`database/mysql/integration01/adoption-empty-down.sql`|`database/mysql/experiments/integration/adoption-empty-down.sql`|跨模块联动 · 回退（integration）|hwjy_i01|映射，业务归类|
|`database/mysql/integration01/adoption.sql`|`database/mysql/experiments/integration/adoption.sql`|跨模块联动 · 正向（integration）|hwjy_i01|映射，业务归类|
|`database/mysql/integration01/empty-down.sql`|`database/mysql/experiments/integration/empty-down.sql`|跨模块联动 · 回退（integration）|hwjy_i01|映射，业务归类|
|`database/mysql/integration01/engagement.sql`|`database/mysql/experiments/integration/engagement.sql`|跨模块联动 · 正向（integration）|hwjy_i01|映射，业务归类|
|`database/mysql/integration01/mandates-empty-down.sql`|`database/mysql/experiments/integration/mandates-empty-down.sql`|跨模块联动 · 回退（integration）|admincore_host|映射，业务归类|
|`database/mysql/integration01/mandates.sql`|`database/mysql/experiments/integration/mandates.sql`|跨模块联动 · 正向（integration）|admincore_host|映射，业务归类|
|`database/mysql/integration01/platform.sql`|`database/mysql/experiments/integration/platform.sql`|跨模块联动 · 正向（integration）|admincore_host|映射，业务归类|
|`database/mysql/m02-local/main.down.sql`|`database/mysql/experiments/marketing/design/main.down.sql`|营销活动设计 · 回退（marketing/design）|hwjy_m02_main|映射，业务归类|
|`database/mysql/m02-local/main.json`|`database/mysql/experiments/marketing/design/main.json`|营销活动设计 · 清单（marketing/design）|hwjy_m02_main|映射，业务归类|
|`database/mysql/m02-local/main.sql`|`database/mysql/experiments/marketing/design/main.sql`|营销活动设计 · 正向（marketing/design）|hwjy_m02_main|映射，业务归类|
|`database/mysql/manifest.json`|`database/mysql/manifest.json`|按库登记 · 清单（integration）|P0 独立库|原位，固定输入|
|`database/mysql/mkt02-local/candidate.json`|`database/mysql/experiments/membership/candidate.json`|会员参与及奖励 · 清单（membership）|hwjy_mkt02|映射，业务归类|
|`database/mysql/mkt02-local/down.sql`|`database/mysql/experiments/membership/down.sql`|会员参与及奖励 · 回退（membership）|hwjy_mkt02|映射，业务归类|
|`database/mysql/mkt02-local/up.sql`|`database/mysql/experiments/membership/up.sql`|会员参与及奖励 · 正向（membership）|hwjy_mkt02|映射，业务归类|
|`database/mysql/mkt03-local/candidate.json`|`database/mysql/experiments/channel/orders/candidate.json`|订单及退货 · 清单（channel/orders）|admincore_host|映射，业务归类|
|`database/mysql/mkt03-local/down.sql`|`database/mysql/experiments/channel/orders/down.sql`|订单及退货 · 回退（channel/orders）|admincore_host|映射，业务归类|
|`database/mysql/mkt03-local/up.sql`|`database/mysql/experiments/channel/orders/up.sql`|订单及退货 · 正向（channel/orders）|admincore_host|映射，业务归类|
|`database/mysql/mkt04-local/candidate.json`|`database/mysql/experiments/marketing/participation/candidate.json`|参与唯一约束 · 清单（marketing/participation）|hwjy_i01|映射，业务归类|
|`database/mysql/mkt04-local/check.sql`|`database/mysql/experiments/marketing/participation/check.sql`|参与唯一约束 · 核对（marketing/participation）|hwjy_i01|映射，业务归类|
|`database/mysql/mkt04-local/down.sql`|`database/mysql/experiments/marketing/participation/down.sql`|参与唯一约束 · 回退（marketing/participation）|hwjy_i01|映射，业务归类|
|`database/mysql/mkt04-local/up.sql`|`database/mysql/experiments/marketing/participation/up.sql`|参与唯一约束 · 正向（marketing/participation）|hwjy_i01|映射，业务归类|
|`database/mysql/mkt05/20261231.705.down.sql`|`database/mysql/experiments/marketing/campaign/20261231.705.down.sql`|活动模板、配置和履约 · 回退（marketing/campaign）|admincore_host|映射，业务归类|
|`database/mysql/mkt05/20261231.705.up.sql`|`database/mysql/experiments/marketing/campaign/20261231.705.up.sql`|活动模板、配置和履约 · 正向（marketing/campaign）|admincore_host|映射，业务归类|
|`database/mysql/mkt05/manifest.json`|`database/mysql/experiments/marketing/campaign/manifest.json`|活动模板、配置和履约 · 清单（marketing/campaign）|admincore_host|映射，业务归类|
|`database/mysql/mkt05/menu.sql`|`database/mysql/experiments/marketing/campaign/menu.sql`|活动菜单及授权定义（marketing/campaign）|admincore_host|映射，业务归类|
|`database/mysql/nd-product/20261231.951.check.sql`|`database/mysql/experiments/product/adoption/20261231.951.check.sql`|商品映射与采用 · 核对（product/adoption）|admincore_host|映射，业务归类|
|`database/mysql/nd-product/20261231.951.down.sql`|`database/mysql/experiments/product/adoption/20261231.951.down.sql`|商品映射与采用 · 回退（product/adoption）|admincore_host|映射，业务归类|
|`database/mysql/nd-product/20261231.951.up.sql`|`database/mysql/experiments/product/adoption/20261231.951.up.sql`|商品映射与采用 · 正向（product/adoption）|admincore_host|映射，业务归类|
|`database/mysql/nd-product/20261231.952.check.sql`|`database/mysql/experiments/product/adoption/20261231.952.check.sql`|商品映射与采用 · 核对（product/adoption）|admincore_host|映射，业务归类|
|`database/mysql/nd-product/20261231.952.down.sql`|`database/mysql/experiments/product/adoption/20261231.952.down.sql`|商品映射与采用 · 回退（product/adoption）|admincore_host|映射，业务归类|
|`database/mysql/nd-product/20261231.952.up.sql`|`database/mysql/experiments/product/adoption/20261231.952.up.sql`|商品映射与采用 · 正向（product/adoption）|admincore_host|映射，业务归类|
|`database/mysql/nd-product/manifest.json`|`database/mysql/experiments/product/adoption/manifest.json`|商品映射与采用 · 清单（product/adoption）|admincore_host|映射，业务归类|
|`database/mysql/nd-product/v210.json`|`database/mysql/experiments/product/adoption/v210.json`|商品映射与采用 · 清单（product/adoption）|admincore_host|映射，业务归类|
|`database/mysql/platform02/menu.down.sql`|`database/mysql/experiments/platform/menu.down.sql`|菜单和权限 · 回退（platform）|admincore_host|映射，业务归类|
|`database/mysql/platform02/menu.sql`|`database/mysql/experiments/platform/menu.sql`|菜单和权限 · 正向（platform）|admincore_host|映射，业务归类|
|`database/mysql/pub01-main.json`|`database/mysql/pub01-main.json`|按库登记 · 清单（integration）|admincore_host 目录试验|原位，固定输入|
|`database/mysql/rollback/V20260916.002_platform_baseline_rollback.sql`|`database/mysql/rollback/V20260916.002_platform_baseline_rollback.sql`|平台基础表 · 回退（platform）|P0 独立验收库|原位，固定输入|
|`database/platform02.json`|`database/platform02.json`|联验与导航 · 清单（integration）|admincore_host|原位，固定输入|
|`tools/Hwjy.G2/fixtures.sql`|`tools/Hwjy.G2/fixtures.sql`|消息测试 · 样例（messaging）|hwjy_g2_test|原位，固定输入|
|`tools/Nanda.Segments/Lab/candidate.sql`|`tools/Nanda.Segments/Lab/candidate.sql`|分段落地夹具 · 正向（collection）|hwjy_g103_ods|原位，固定输入|
|`tools/data01/fixture.sql`|`tools/data01/fixture.sql`|治理映射、审核及事实 · 样例（governance）|data01_ods|原位，固定输入|
|`tools/m02lab/Reconcile.sql`|`tools/m02lab/Reconcile.sql`|活动对账 · 核对（marketing）|hwjy_m02_main|原位，固定输入|
