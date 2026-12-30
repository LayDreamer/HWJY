CREATE TABLE std_nd_fact (
 org_id BIGINT NOT NULL, scope_version_id BIGINT NOT NULL, object_id BIGINT NOT NULL, row_id BIGINT NOT NULL,
 observation_id BIGINT NOT NULL, input_id BIGINT NOT NULL, change_kind VARCHAR(24) NOT NULL,
 fields_json JSON NOT NULL, review_note VARCHAR(512) NOT NULL, observed_at DATETIME(6) NOT NULL,
 PRIMARY KEY(org_id,scope_version_id,object_id,row_id), INDEX ix_nd_input(input_id,observation_id)
);
CREATE TABLE int_nd_task (
 id BIGINT AUTO_INCREMENT PRIMARY KEY, org_id BIGINT NOT NULL, alias_name VARCHAR(20) NOT NULL, kind VARCHAR(16) NOT NULL,
 run_id BIGINT, state VARCHAR(16) NOT NULL, period_sec INT NOT NULL, due_at DATETIME(6) NOT NULL,
 actor BIGINT NOT NULL, fence BIGINT NOT NULL DEFAULT 0, heartbeat DATETIME(6), last_error VARCHAR(64),
 cycle INT NOT NULL DEFAULT 1, created_at DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
 INDEX ix_nd_due(state,due_at,id), INDEX ix_nd_tasks(org_id,alias_name,id)
);
CREATE TABLE int_nd_command (
 actor BIGINT NOT NULL, request_id CHAR(36) NOT NULL, digest CHAR(64) NOT NULL, org_id BIGINT NOT NULL,
 action_name VARCHAR(32) NOT NULL, alias_name VARCHAR(20) NOT NULL, result_id VARCHAR(80) NOT NULL, at_utc DATETIME(6) NOT NULL,
 PRIMARY KEY(actor,request_id), INDEX ix_nd_actor(org_id,at_utc)
);
CREATE TABLE mdm_nd_link (
 id BIGINT AUTO_INCREMENT PRIMARY KEY, org_id BIGINT NOT NULL, object_id BIGINT NOT NULL, row_id BIGINT NOT NULL,
 target_code VARCHAR(40), basis VARCHAR(80) NOT NULL, creator BIGINT NOT NULL, reviewer BIGINT,
 requested_at DATETIME(6) NOT NULL, valid_from DATETIME(6), valid_to DATETIME(6), source_round BIGINT NOT NULL,
 slot TINYINT GENERATED ALWAYS AS (IF(valid_from IS NULL,0,IF(valid_to IS NULL,1,NULL))) STORED,
 UNIQUE(org_id,object_id,row_id,slot), CHECK(valid_to IS NULL OR valid_to>valid_from),
 CHECK(reviewer IS NULL OR reviewer<>creator)
);
CREATE TABLE int_nd_setting (
 alias_name VARCHAR(20) PRIMARY KEY, enabled BOOL NOT NULL, page_size INT NOT NULL, timeout_sec INT NOT NULL,
 retries INT NOT NULL, version_no INT NOT NULL, CHECK(page_size BETWEEN 1 AND 500 AND timeout_sec BETWEEN 1 AND 30 AND retries BETWEEN 0 AND 4)
);
INSERT INTO int_nd_setting VALUES ('master',1,64,20,2,3),('pack',1,64,20,2,3),('flow',1,64,20,2,3),('campaign',1,64,20,2,3),('events',1,64,20,2,3),('redeem',1,64,20,2,3);
START TRANSACTION;
INSERT INTO base_view(Id,ParentId,Name,Label,Path,Cache,Sort,Enabled,IsDeleted) VALUES
(726122900000010,161227168432197,'g1/center','南大采集中心','g1/center/index',0,90,1,0);
INSERT INTO base_permission(Id,ParentId,Label,Code,Type,ViewId,Name,Path,Icon,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted) VALUES
(726122900000020,161227168763974,'南大采集中心',NULL,2,726122900000010,'g1/center','/platform/system/g1-center','ele-Connection',0,0,0,0,0,0,0,0,90,1,0);
INSERT INTO base_permission(Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted) VALUES(726122900000100,726122900000020,'运行看板','api:admin:nanda:board',3,0,0,0,0,0,0,0,0,0,1,0);
INSERT INTO base_api(Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted) VALUES(726122900000200,726122800000199,'运行看板','/api/admin/nanda/board','POST',1,0,0,0,1,0);
INSERT INTO base_permission_api(Id,PermissionId,ApiId) VALUES(726122900000300,726122900000100,726122900000200);
INSERT INTO base_permission(Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted) VALUES(726122900000101,726122900000020,'历史证据','api:admin:nanda:browse',3,0,0,0,0,0,0,0,0,1,1,0);
INSERT INTO base_api(Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted) VALUES(726122900000201,726122800000199,'历史证据','/api/admin/nanda/browse','POST',1,0,0,1,1,0);
INSERT INTO base_permission_api(Id,PermissionId,ApiId) VALUES(726122900000301,726122900000101,726122900000201);
INSERT INTO base_permission(Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted) VALUES(726122900000102,726122900000020,'来源配置','api:admin:nanda:configure',3,0,0,0,0,0,0,0,0,2,1,0);
INSERT INTO base_api(Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted) VALUES(726122900000202,726122800000199,'来源配置','/api/admin/nanda/configure','POST',1,0,0,2,1,0);
INSERT INTO base_permission_api(Id,PermissionId,ApiId) VALUES(726122900000302,726122900000102,726122900000202);
INSERT INTO base_permission(Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted) VALUES(726122900000103,726122900000020,'执行任务','api:admin:nanda:dispatch',3,0,0,0,0,0,0,0,0,3,1,0);
INSERT INTO base_api(Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted) VALUES(726122900000203,726122800000199,'执行任务','/api/admin/nanda/dispatch','POST',1,0,0,3,1,0);
INSERT INTO base_permission_api(Id,PermissionId,ApiId) VALUES(726122900000303,726122900000103,726122900000203);
INSERT INTO base_permission(Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted) VALUES(726122900000104,726122900000020,'治理重放','api:admin:nanda:replay',3,0,0,0,0,0,0,0,0,4,1,0);
INSERT INTO base_api(Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted) VALUES(726122900000204,726122800000199,'治理重放','/api/admin/nanda/replay','POST',1,0,0,4,1,0);
INSERT INTO base_permission_api(Id,PermissionId,ApiId) VALUES(726122900000304,726122900000104,726122900000204);
INSERT INTO base_permission(Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted) VALUES(726122900000105,726122900000020,'脱敏导出','api:admin:nanda:export',3,0,0,0,0,0,0,0,0,5,1,0);
INSERT INTO base_api(Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted) VALUES(726122900000205,726122800000199,'脱敏导出','/api/admin/nanda/export','POST',1,0,0,5,1,0);
INSERT INTO base_permission_api(Id,PermissionId,ApiId) VALUES(726122900000305,726122900000105,726122900000205);
INSERT INTO base_permission(Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted) VALUES(726122900000106,726122900000020,'映射申请','api:admin:nanda:maintain',3,0,0,0,0,0,0,0,0,6,1,0);
INSERT INTO base_api(Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted) VALUES(726122900000206,726122800000199,'映射申请','/api/admin/nanda/maintain','POST',1,0,0,6,1,0);
INSERT INTO base_permission_api(Id,PermissionId,ApiId) VALUES(726122900000306,726122900000106,726122900000206);
INSERT INTO base_permission(Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted) VALUES(726122900000107,726122900000020,'异常办理','api:admin:nanda:handle',3,0,0,0,0,0,0,0,0,7,1,0);
INSERT INTO base_api(Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted) VALUES(726122900000207,726122800000199,'异常办理','/api/admin/nanda/handle','POST',1,0,0,7,1,0);
INSERT INTO base_permission_api(Id,PermissionId,ApiId) VALUES(726122900000307,726122900000107,726122900000207);
INSERT INTO base_permission(Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted) VALUES(726122900000108,726122900000020,'异人复核','api:admin:nanda:review',3,0,0,0,0,0,0,0,0,8,1,0);
INSERT INTO base_api(Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted) VALUES(726122900000208,726122800000199,'异人复核','/api/admin/nanda/review','POST',1,0,0,8,1,0);
INSERT INTO base_permission_api(Id,PermissionId,ApiId) VALUES(726122900000308,726122900000108,726122900000208);
INSERT INTO base_permission(Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted) VALUES(726122900000109,726122900000020,'映射复核','api:admin:nanda:approve',3,0,0,0,0,0,0,0,0,9,1,0);
INSERT INTO base_api(Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted) VALUES(726122900000209,726122800000199,'映射复核','/api/admin/nanda/approve','POST',1,0,0,9,1,0);
INSERT INTO base_permission_api(Id,PermissionId,ApiId) VALUES(726122900000309,726122900000109,726122900000209);
INSERT INTO base_permission(Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted) VALUES(726122900000110,726122900000020,'综合合成域','api:admin:nanda:sandbox-scope',3,0,0,0,0,0,0,0,0,10,1,0);
INSERT INTO base_role_permission(Id,RoleId,PermissionId)
SELECT 12000000000000+Id,726122800001003,Id FROM base_permission WHERE Id BETWEEN 726122900000020 AND 726122900000110;
INSERT INTO base_role_permission(Id,RoleId,PermissionId)
SELECT 13000000000000+Id,726122800001004,Id FROM base_permission WHERE Id IN (726122900000020,726122900000100,726122900000101,726122900000110);
COMMIT;
