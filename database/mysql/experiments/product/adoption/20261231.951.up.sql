-- Dedicated local PUB-01 + G2 only. Single full-snapshot intake.
CREATE TABLE mdm_nd_run (
 job varchar(32) PRIMARY KEY, org bigint NOT NULL, instance varchar(64) NOT NULL,
 company int NOT NULL, object_name varchar(32) NOT NULL, run_id bigint NOT NULL,
 started datetime(6) NOT NULL, ended datetime(6) NOT NULL, published datetime(6) NOT NULL,
 expected int NOT NULL, added int NOT NULL, changed int NOT NULL, digest char(64) NOT NULL,
 UNIQUE(instance,company,object_name,run_id), CHECK(object_name='Product' AND expected>0)
);
CREATE TABLE mdm_nd_mapping (
 id bigint PRIMARY KEY AUTO_INCREMENT, job varchar(32) NOT NULL, org bigint NOT NULL,
 source_id varchar(32) NOT NULL, raw_json json NOT NULL, raw_digest char(64) NOT NULL,
 normalized_code varchar(200) NOT NULL, normalized_name varchar(200) NOT NULL,
 spec varchar(200) NOT NULL, unit_name varchar(60) NOT NULL, pack_unit varchar(30) NOT NULL DEFAULT '',
 factor decimal(16,6), flags varchar(600) NOT NULL, status varchar(16) NOT NULL,
 candidate bigint, item bigint, rev int NOT NULL DEFAULT 1, basis varchar(300) NOT NULL,
 operator_id bigint NOT NULL, reviewer_id bigint, effective datetime(6), updated datetime(6) NOT NULL,
 UNIQUE(job,source_id), INDEX(org,status,id), INDEX(org,item), FOREIGN KEY(job) REFERENCES mdm_nd_run(job),
 CHECK(status IN ('Pending','Review','Rejected','Adopted','Archived')),
 CHECK((status='Adopted')=(item IS NOT NULL)), CHECK(factor IS NULL OR factor>0)
);
CREATE TABLE mdm_nd_history (
 request_id char(64) PRIMARY KEY, digest char(64) NOT NULL, mapping_id bigint NOT NULL,
 revision int NOT NULL, action_name varchar(32) NOT NULL, actor bigint NOT NULL, occurred datetime(6) NOT NULL,
 snapshot json NOT NULL, UNIQUE(mapping_id,revision), FOREIGN KEY(mapping_id) REFERENCES mdm_nd_mapping(id)
);
START TRANSACTION;
INSERT INTO base_view (Id,ParentId,Name,Label,Path,Cache,Sort,Enabled,IsDeleted) VALUES
(726123195100001,161227168432197,'data01/products','基础数据与治理','data01/products/index',0,92,1,0),
(726123195100002,161227168432197,'marketing/selection','盘点选品','marketing/stocktake/index',0,93,1,0);
INSERT INTO base_permission (Id,ParentId,Label,Code,Type,ViewId,Name,Path,Icon,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted) VALUES
(726123195100010,161227168497733,'数据统计中台',NULL,1,NULL,'platform/nd','/platform/nd','ele-DataAnalysis',0,0,0,0,0,0,0,0,92,1,0),
(726123195100011,726123195100010,'基础数据与治理',NULL,2,726123195100001,'data01/products','/platform/nd/products','ele-Goods',0,0,0,0,0,0,0,0,1,1,0),
(726123195100012,726123195100010,'盘点选品',NULL,2,726123195100002,'marketing/selection','/platform/nd/selection','ele-Box',0,0,0,0,0,0,0,0,2,1,0),
(726123195100020,726123195100011,'来源查询','api:admin:catalog:ndpage',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,0,1,0),
(726123195100021,726123195100011,'提交治理','api:admin:catalog:ndsubmit',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,1,1,0),
(726123195100022,726123195100011,'复核治理','api:admin:catalog:ndreview',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,2,1,0);
INSERT INTO base_api (Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted)
 SELECT Id+20,726122930100030,Label,CONCAT('/api/admin/catalog/',SUBSTRING_INDEX(Code,':',-1)),IF(Id=726123195100020,'GET','POST'),1,0,0,Sort,1,0
 FROM base_permission WHERE Id BETWEEN 726123195100020 AND 726123195100022;
INSERT INTO base_permission_api (Id,PermissionId,ApiId)
 SELECT Id+40,Id,Id+20 FROM base_permission WHERE Id BETWEEN 726123195100020 AND 726123195100022;
-- Only pre-provisioned rehearsal roles, no grant to other orgs or administrator.
INSERT INTO base_role_permission (Id,RoleId,PermissionId)
 SELECT p.Id+IF(r.Code='pubalpha',100,200),r.Id,p.Id FROM base_role r JOIN base_permission p
 ON p.Id IN (726123195100010,726123195100011,726123195100012,726123195100020,
 IF(r.Code='pubalpha',726123195100021,726123195100022))
 WHERE r.Id IN (726122930120001,726122930120003) AND r.Code IN ('pubalpha','pubview');
COMMIT;
