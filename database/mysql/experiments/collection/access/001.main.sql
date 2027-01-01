-- Local proof. Admin roles, orgs and dictionary provide the reference data.
CREATE TABLE pub_worker_lease (
 resource_key VARCHAR(96) PRIMARY KEY, holder_id VARCHAR(64),
 fencing_token BIGINT NOT NULL DEFAULT 0, expires_at DATETIME(6)
);
INSERT INTO pub_worker_lease(resource_key) VALUES ('goods');
CREATE TABLE mdm_product (
 id BIGINT PRIMARY KEY AUTO_INCREMENT, product_code VARCHAR(64) NOT NULL UNIQUE, product_name VARCHAR(200) NOT NULL,
 spec VARCHAR(200), base_uom_id BIGINT NOT NULL, category_id BIGINT NOT NULL, subject_id BIGINT NOT NULL,
 org_id BIGINT NOT NULL, status VARCHAR(24) NOT NULL, row_ver BIGINT NOT NULL,
 approved_by BIGINT NOT NULL, evidence_ref VARCHAR(128) NOT NULL,
 INDEX(org_id,status,id)
);
-- A revision records the whole command, including an unbind with no new open mapping.
CREATE TABLE mdm_mapping_revision (
 id BIGINT PRIMARY KEY, subject_id BIGINT NOT NULL, org_id BIGINT NOT NULL, actor BIGINT NOT NULL,
 request_key VARCHAR(80) NOT NULL, request_digest CHAR(64) NOT NULL, action VARCHAR(16) NOT NULL,
 evidence_ref VARCHAR(128) NOT NULL, effective_at DATETIME(6) NOT NULL, product_id BIGINT NOT NULL,
 UNIQUE(subject_id,org_id,actor,request_key)
);
CREATE TABLE mdm_product_mapping (
 id BIGINT PRIMARY KEY AUTO_INCREMENT, source_object_id BIGINT NOT NULL, source_key VARCHAR(256) NOT NULL,
 product_id BIGINT NOT NULL, mapping_version BIGINT NOT NULL, valid_from DATETIME(6) NOT NULL, valid_to DATETIME(6),
 open_slot TINYINT GENERATED ALWAYS AS (IF(valid_to IS NULL,1,NULL)) STORED,
 approved_by BIGINT NOT NULL, evidence_ref VARCHAR(128) NOT NULL, scope_version_id BIGINT NOT NULL, observation_id BIGINT NOT NULL,
 UNIQUE(source_object_id,source_key,mapping_version), UNIQUE(source_object_id,source_key,open_slot),
 INDEX(product_id,valid_from), CHECK(valid_to IS NULL OR valid_to>valid_from),
 FOREIGN KEY(product_id) REFERENCES mdm_product(id), FOREIGN KEY(mapping_version) REFERENCES mdm_mapping_revision(id)
);
CREATE TABLE dq_issue (
 id BIGINT PRIMARY KEY AUTO_INCREMENT, issue_key VARCHAR(384) NOT NULL UNIQUE, reason_code VARCHAR(64) NOT NULL,
 detected_scope_version_id BIGINT NOT NULL, observation_id BIGINT, source_object_id BIGINT NOT NULL,
 details VARCHAR(512) NOT NULL, state VARCHAR(16) NOT NULL DEFAULT 'Pending',
 owner_id BIGINT, handled_by BIGINT, reviewer_id BIGINT, resolution_code VARCHAR(64),
 evidence_ref VARCHAR(128), handled_at DATETIME(6), resolved_at DATETIME(6),
 handle_key VARCHAR(80), review_key VARCHAR(80), review_ref VARCHAR(128),
 UNIQUE(handled_by,handle_key), UNIQUE(reviewer_id,review_key),
 INDEX(state,owner_id,id), INDEX(detected_scope_version_id,observation_id)
);
CREATE TABLE std_projection_applied (
 id BIGINT PRIMARY KEY AUTO_INCREMENT, projector_id VARCHAR(32) NOT NULL, scope_version_id BIGINT NOT NULL,
 projector_version BIGINT NOT NULL, mapping_version BIGINT NOT NULL, subject_key VARCHAR(128) NOT NULL,
 applied_at DATETIME(6) NOT NULL, result_ref VARCHAR(128) NOT NULL, inputs JSON NOT NULL,
 publish_seq BIGINT NOT NULL, visible BOOL NOT NULL,
 UNIQUE(projector_id,scope_version_id,projector_version,mapping_version,subject_key),
 INDEX(projector_id,visible,publish_seq,mapping_version)
);

START TRANSACTION;
INSERT INTO base_org(Id,ParentId,Name,Code,MemberCount,Enabled,Sort,IsDeleted) VALUES
(726122800001001,0,'本机联验组织','G1-LOCAL',3,1,1,0),
(726122800001002,0,'本机异组织','G1-FOREIGN',1,1,2,0);
INSERT INTO base_role(Id,ParentId,Name,Code,Type,DataScope,Hidden,Sort,IsDeleted) VALUES
(726122800001003,0,'本机采集联验员','G1-Operator',2,3,0,1,0),
(726122800001004,0,'本机商品查阅员','G1-Reader',2,3,0,2,0);
INSERT INTO base_dict_type(Id,ParentId,Name,Code,Enabled,IsTree,Sort,IsDeleted) VALUES
(726122800001011,0,'本机商品分类','G1-Category',1,0,1,0),(726122800001012,0,'本机基础单位','G1-UOM',1,0,2,0);
INSERT INTO base_dict(Id,ParentId,DictTypeId,Name,Code,Value,Enabled,Sort,IsDeleted) VALUES
(726122800001021,0,726122800001011,'联验样品','G1-SAMPLE','SAMPLE',1,1,0),(726122800001022,0,726122800001012,'件（测试）','G1-UNIT','UNIT',1,1,0);
INSERT INTO base_view(Id,ParentId,Name,Label,Path,Cache,Sort,Enabled,IsDeleted) VALUES
(726122800000010,161227168432197,'g1/runs','采集任务管理','g1/runs/index',0,91,1,0),
(726122800000011,161227168432197,'g1/products','南大来源商品','g1/products/index',0,92,1,0),
(726122800000012,161227168432197,'g1/unified','统一商品管理','g1/unified/index',0,93,1,0),
(726122800000013,161227168432197,'g1/trace','南大业务追溯','g1/trace/index',0,94,1,0);
INSERT INTO base_permission(Id,ParentId,Label,Code,Type,ViewId,Name,Path,Icon,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted) VALUES
(726122800000020,161227168763974,'采集任务管理',NULL,2,726122800000010,'g1/runs','/platform/system/g1-runs','ele-DataAnalysis',0,0,0,0,0,0,0,0,91,1,0),
(726122800000021,161227168763974,'南大来源商品',NULL,2,726122800000011,'g1/products','/platform/system/g1-products','ele-Box',0,0,0,0,0,0,0,0,92,1,0),
(726122800000022,161227168763974,'统一商品管理',NULL,2,726122800000012,'g1/unified','/platform/system/g1-unified','ele-Goods',0,0,0,0,0,0,0,0,93,1,0),
(726122800000023,161227168763974,'南大业务追溯',NULL,2,726122800000013,'g1/trace','/platform/system/g1-trace','ele-Connection',0,0,0,0,0,0,0,0,94,1,0),
(726122800000100,726122800000020,'采集列表','api:admin:nanda:runs',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,0,1,0),
(726122800000101,726122800000020,'批次与版本','api:admin:nanda:run',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,1,1,0),
(726122800000102,726122800000021,'来源列表','api:admin:nanda:products',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,2,1,0),
(726122800000103,726122800000021,'来源详情','api:admin:nanda:product',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,3,1,0),
(726122800000104,726122800000021,'核查列表','api:admin:nanda:issues',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,4,1,0),
(726122800000105,726122800000021,'核查详情','api:admin:nanda:issue',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,5,1,0),
(726122800000106,726122800000022,'统一商品列表','api:admin:nanda:unified',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,6,1,0),
(726122800000107,726122800000022,'统一商品详情','api:admin:nanda:detail',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,7,1,0),
(726122800000108,726122800000023,'业务追溯','api:admin:nanda:trace',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,8,1,0),
(726122800000109,726122800000021,'原始载荷','api:admin:nanda:raw',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,9,1,0),
(726122800000110,726122800000022,'测试映射','api:admin:nanda:change',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,10,1,0),
(726122800000111,726122800000021,'处理及复核','api:admin:nanda:resolve',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,11,1,0),
(726122800000112,726122800000021,'商品模拟来源','api:admin:nanda:product-scope',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,12,1,0),
(726122800000113,726122800000023,'活动模拟来源','api:admin:nanda:activity-scope',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,13,1,0);
INSERT INTO base_api(Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted) VALUES
(726122800000199,373083895201861,'南大采集联验','nanda',NULL,1,0,0,91,1,0),
(726122800000200,726122800000199,'采集列表','/api/admin/nanda/runs','GET',1,0,0,0,1,0),
(726122800000201,726122800000199,'批次与版本','/api/admin/nanda/run','GET',1,0,0,1,1,0),
(726122800000202,726122800000199,'来源列表','/api/admin/nanda/products','GET',1,0,0,2,1,0),
(726122800000203,726122800000199,'来源详情','/api/admin/nanda/product','GET',1,0,0,3,1,0),
(726122800000204,726122800000199,'核查列表','/api/admin/nanda/issues','GET',1,0,0,4,1,0),
(726122800000205,726122800000199,'核查详情','/api/admin/nanda/issue','GET',1,0,0,5,1,0),
(726122800000206,726122800000199,'统一商品列表','/api/admin/nanda/unified','GET',1,0,0,6,1,0),
(726122800000207,726122800000199,'统一商品详情','/api/admin/nanda/detail','GET',1,0,0,7,1,0),
(726122800000208,726122800000199,'业务追溯','/api/admin/nanda/trace','GET',1,0,0,8,1,0),
(726122800000209,726122800000199,'原始载荷','/api/admin/nanda/raw','GET',1,0,0,9,1,0),
(726122800000210,726122800000199,'测试映射','/api/admin/nanda/change','POST',1,0,0,10,1,0),
(726122800000211,726122800000199,'处理及复核','/api/admin/nanda/resolve','POST',1,0,0,11,1,0);
INSERT INTO base_permission_api(Id,PermissionId,ApiId) VALUES
(726122800000300,726122800000100,726122800000200),
(726122800000301,726122800000101,726122800000201),
(726122800000302,726122800000102,726122800000202),
(726122800000303,726122800000103,726122800000203),
(726122800000304,726122800000104,726122800000204),
(726122800000305,726122800000105,726122800000205),
(726122800000306,726122800000106,726122800000206),
(726122800000307,726122800000107,726122800000207),
(726122800000308,726122800000108,726122800000208),
(726122800000309,726122800000109,726122800000209),
(726122800000310,726122800000110,726122800000210),
(726122800000311,726122800000111,726122800000211);
INSERT INTO base_role_permission(Id,RoleId,PermissionId)
SELECT 10000000000000+Id,726122800001003,Id FROM base_permission WHERE Id BETWEEN 726122800000020 AND 726122800000113
OR Id IN(161227168497733,161227168763974) OR Path='/platform/workbench';
INSERT INTO base_role_permission(Id,RoleId,PermissionId)
SELECT 11000000000000+Id,726122800001004,Id FROM base_permission WHERE Id IN(161227168497733,161227168763974,726122800000021,726122800000102,726122800000103,726122800000104,726122800000105,726122800000112)
OR Path='/platform/workbench';
COMMIT;
