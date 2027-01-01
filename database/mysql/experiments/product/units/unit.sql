-- Local only. Refuse collisions before creating any durable object.
CREATE TEMPORARY TABLE a04_guard (n BIGINT NOT NULL CHECK(n=0));
INSERT INTO a04_guard SELECT DATABASE()<>'hwjy_a04_main';
INSERT INTO a04_guard SELECT COUNT(*) FROM base_permission WHERE Id BETWEEN 740403000000100 AND 740403000000110 OR Code LIKE 'api:admin:unit-review:%' OR Path='/platform/system/g1-unit-review';
INSERT INTO a04_guard SELECT COUNT(*) FROM base_view WHERE Id=740403000000099 OR Path='g1/unit-review/index';
INSERT INTO a04_guard SELECT COUNT(*) FROM base_api WHERE Id BETWEEN 740403000000200 AND 740403000000210 OR Path LIKE '/api/admin/unit-review/%';
INSERT INTO a04_guard SELECT COUNT(*) FROM base_permission_api WHERE Id BETWEEN 740403000000301 AND 740403000000310;
INSERT INTO a04_guard SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name IN ('std_ur_line','std_ur_event','std_ur_command','std_ur_scope');
DROP TEMPORARY TABLE a04_guard;

CREATE TABLE std_ur_scope (
  org_id BIGINT NOT NULL, subject_id BIGINT NOT NULL, role_id BIGINT NOT NULL,
  source_instance VARCHAR(32) NOT NULL, enabled BOOLEAN NOT NULL,
  PRIMARY KEY(org_id,subject_id,role_id,source_instance)
) ENGINE=InnoDB COLLATE=utf8mb4_0900_bin;
CREATE TABLE std_ur_line (
  id BIGINT NOT NULL PRIMARY KEY, subject_id BIGINT NOT NULL, org_id BIGINT NOT NULL,
  source_instance VARCHAR(32) NOT NULL, company VARCHAR(64) NOT NULL, source_key VARCHAR(128) NOT NULL,
  batch_id VARCHAR(48) NOT NULL, source_version VARCHAR(48) NOT NULL, original JSON NOT NULL,
  revision INT NOT NULL, state VARCHAR(24) NOT NULL, reason VARCHAR(48), current_result JSON NOT NULL,
  UNIQUE KEY ux_ur_physical(subject_id,org_id,source_instance,company,source_key),
  KEY ix_ur_review(subject_id,org_id,batch_id,reason,state),
  CHECK(revision>0 AND state IN ('Pending','Submitted','Reviewed','Queued','Awaiting','Closed'))
) ENGINE=InnoDB COLLATE=utf8mb4_0900_bin;
CREATE TABLE std_ur_command (
  subject_id BIGINT NOT NULL, org_id BIGINT NOT NULL, actor BIGINT NOT NULL,
  request_key CHAR(36) CHARACTER SET ascii NOT NULL, action_name VARCHAR(16) NOT NULL,
  line_id BIGINT, digest CHAR(64) CHARACTER SET ascii NOT NULL, receipt JSON NOT NULL,
  at_utc DATETIME(6) NOT NULL, PRIMARY KEY(subject_id,org_id,actor,request_key)
) ENGINE=InnoDB COLLATE=utf8mb4_0900_bin;
CREATE TABLE std_ur_event (
  line_id BIGINT NOT NULL, revision INT NOT NULL, actor BIGINT NOT NULL,
  action_name VARCHAR(16) NOT NULL, evidence_ref VARCHAR(48), decision VARCHAR(16),
  before_result JSON, after_result JSON NOT NULL, at_utc DATETIME(6) NOT NULL,
  request_key CHAR(36) CHARACTER SET ascii NOT NULL,
  PRIMARY KEY (line_id,revision), KEY ix_ur_evidence(actor,request_key),
  CONSTRAINT fk_ur_line FOREIGN KEY(line_id) REFERENCES std_ur_line(id)
) ENGINE=InnoDB COLLATE=utf8mb4_0900_bin;

START TRANSACTION;
INSERT INTO base_view (Id,ParentId,Name,Label,Path,Cache,Sort,Enabled,IsDeleted)
VALUES (740403000000099,161227168432197,'g1/unit-review','规格与单位核查','g1/unit-review/index',0,94,1,0);
INSERT INTO base_permission (Id,ParentId,Label,Code,Type,ViewId,Name,Path,Icon,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (740403000000100,161227168763974,'规格与单位核查',NULL,2,740403000000099,'g1/unit-review','/platform/system/g1-unit-review','ele-ScaleToOriginal',0,0,0,0,0,0,0,0,94,1,0),
(740403000000101,740403000000100,'授权范围','api:admin:unit-review:scope',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,0,1,0),
(740403000000102,740403000000100,'逐行对照','api:admin:unit-review:board',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,1,1,0),
(740403000000103,740403000000100,'凭证历史','api:admin:unit-review:detail',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,2,1,0),
(740403000000104,740403000000100,'按时点核对','api:admin:unit-review:lookup',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,3,1,0),
(740403000000105,740403000000100,'导入样本','api:admin:unit-review:import',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,4,1,0),
(740403000000106,740403000000100,'补证','api:admin:unit-review:propose',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,5,1,0),
(740403000000107,740403000000100,'异人复核','api:admin:unit-review:review',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,6,1,0),
(740403000000108,740403000000100,'排入重处理','api:admin:unit-review:queue',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,7,1,0),
(740403000000109,740403000000100,'重算本行','api:admin:unit-review:replay',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,8,1,0),
(740403000000110,740403000000100,'采用核查','api:admin:unit-review:adopt',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,9,1,0);
INSERT INTO base_api (Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted)
VALUES (740403000000200,373083895201861,'规格与单位核查','unit-review',NULL,1,0,0,94,1,0),
(740403000000201,740403000000200,'授权范围','/api/admin/unit-review/scope','POST',1,0,0,0,1,0),
(740403000000202,740403000000200,'逐行对照','/api/admin/unit-review/board','POST',1,0,0,1,1,0),
(740403000000203,740403000000200,'凭证历史','/api/admin/unit-review/detail','POST',1,0,0,2,1,0),
(740403000000204,740403000000200,'按时点核对','/api/admin/unit-review/lookup','POST',1,0,0,3,1,0),
(740403000000205,740403000000200,'导入样本','/api/admin/unit-review/import','POST',1,0,0,4,1,0),
(740403000000206,740403000000200,'补证','/api/admin/unit-review/propose','POST',1,0,0,5,1,0),
(740403000000207,740403000000200,'异人复核','/api/admin/unit-review/review','POST',1,0,0,6,1,0),
(740403000000208,740403000000200,'排入重处理','/api/admin/unit-review/queue','POST',1,0,0,7,1,0),
(740403000000209,740403000000200,'重算本行','/api/admin/unit-review/replay','POST',1,0,0,8,1,0),
(740403000000210,740403000000200,'采用核查','/api/admin/unit-review/adopt','POST',1,0,0,9,1,0);
INSERT INTO base_permission_api (Id,PermissionId,ApiId) VALUES
(740403000000301,740403000000101,740403000000201),
(740403000000302,740403000000102,740403000000202),
(740403000000303,740403000000103,740403000000203),
(740403000000304,740403000000104,740403000000204),
(740403000000305,740403000000105,740403000000205),
(740403000000306,740403000000106,740403000000206),
(740403000000307,740403000000107,740403000000207),
(740403000000308,740403000000108,740403000000208),
(740403000000309,740403000000109,740403000000209),
(740403000000310,740403000000110,740403000000210);
COMMIT;
