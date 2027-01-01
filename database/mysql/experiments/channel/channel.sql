-- A05 synthetic extension only. All identifiers within one organization/subject.
CREATE TABLE mkt_ch_party (
 OrgId bigint NOT NULL, SubjectId bigint NOT NULL, Code varchar(32) NOT NULL,
 ParentCode varchar(32) NOT NULL, Tier tinyint NOT NULL, Name varchar(80) NOT NULL,
 Region varchar(40) NOT NULL, ManagerId bigint NOT NULL, Enabled boolean NOT NULL,
 Starts date NOT NULL, Ends date NOT NULL, Revision int NOT NULL,
 PRIMARY KEY(OrgId,SubjectId,Code), KEY ix_parent(OrgId,SubjectId,ParentCode),
 CHECK(Tier BETWEEN 1 AND 3 AND Starts<=Ends AND Revision>0)
) ENGINE=InnoDB COLLATE=utf8mb4_0900_bin;
CREATE TABLE mkt_ch_event (
 Seq bigint NOT NULL AUTO_INCREMENT PRIMARY KEY, OrgId bigint NOT NULL, SubjectId bigint NOT NULL,
 ActorId bigint NOT NULL, RequestKey char(64) NOT NULL UNIQUE, Digest char(64) NOT NULL,
 Doc varchar(48) NOT NULL, Kind varchar(16) NOT NULL, RefDoc varchar(48) NOT NULL,
 Party varchar(32) NOT NULL, Peer varchar(32) NOT NULL, Qty int NOT NULL,
 TaskId bigint NOT NULL, Detail json NOT NULL, AtUtc datetime(6) NOT NULL,
 UNIQUE KEY ux_doc(OrgId,SubjectId,Doc), KEY ix_party(OrgId,SubjectId,Party,Seq),
 KEY ix_task(OrgId,SubjectId,TaskId,Seq), KEY ix_ref(OrgId,SubjectId,RefDoc)
) ENGINE=InnoDB COLLATE=utf8mb4_0900_bin;
CREATE TABLE mkt_ch_item (
 OrgId bigint NOT NULL, SubjectId bigint NOT NULL, Physical varchar(160) NOT NULL,
 TaskId bigint NOT NULL, Party varchar(32) NOT NULL, Peer varchar(32) NOT NULL,
 State varchar(12) NOT NULL, LastDoc varchar(48) NOT NULL, Revision int NOT NULL,
 PRIMARY KEY(OrgId,SubjectId,Physical), KEY ix_stock(OrgId,SubjectId,TaskId,State,Party),
 KEY ix_last(OrgId,SubjectId,LastDoc),
 CHECK(State IN ('stock','transit','sold','opened') AND Revision>0)
) ENGINE=InnoDB COLLATE=utf8mb4_0900_bin;
CREATE TABLE mkt_ch_fact (
 EventId varchar(96) PRIMARY KEY, OrgId bigint NOT NULL, SubjectId bigint NOT NULL, TaskId bigint NOT NULL,
 Doc varchar(48) NOT NULL, Party varchar(32) NOT NULL, StockDelta int NOT NULL, TransitDelta int NOT NULL,
 NetSale int NOT NULL, Opened int NOT NULL, Happened datetime(6) NOT NULL,
 UNIQUE KEY ux_fact(OrgId,SubjectId,Doc), KEY ix_period(OrgId,SubjectId,TaskId,Happened)
) ENGINE=InnoDB COLLATE=utf8mb4_0900_bin;

START TRANSACTION;
INSERT INTO base_view (Id,ParentId,Name,Label,Path,Cache,Sort,Enabled,IsDeleted)
VALUES (850810000000000010,161227168432197,'marketingChannel','渠道与库存','marketing/channel/index',0,92,1,0);
INSERT INTO base_permission (Id,ParentId,Label,Code,Type,ViewId,Name,Path,Icon,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (850810000000000001,161227168763974,'渠道与库存',NULL,2,850810000000000010,'marketingChannel','/marketing/channel','ele-Van',0,0,0,0,0,0,0,0,92,1,0),
(850810000000000002,850810000000000001,'办理范围','api:admin:channel:scope',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,0,1,0),
(850810000000000003,850810000000000001,'渠道及台账','api:admin:channel:page',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,1,1,0),
(850810000000000004,850810000000000001,'原单','api:admin:channel:detail',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,2,1,0),
(850810000000000005,850810000000000001,'维护渠道','api:admin:channel:save',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,3,1,0),
(850810000000000006,850810000000000001,'收发及动销','api:admin:channel:move',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,4,1,0),
(850810000000000007,850810000000000001,'识码','api:admin:channel:trace',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,5,1,0),
(850810000000000008,850810000000000001,'异常核查','api:admin:channel:note',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,6,1,0);
INSERT INTO base_api (Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted)
VALUES (850810000000000020,373083895201861,'渠道与库存','channel',NULL,1,0,0,92,1,0),
(850810000000000021,850810000000000020,'办理范围','/api/admin/channel/scope','GET',1,0,0,0,1,0),
(850810000000000022,850810000000000020,'渠道及台账','/api/admin/channel/page','POST',1,0,0,1,1,0),
(850810000000000023,850810000000000020,'原单','/api/admin/channel/detail','POST',1,0,0,2,1,0),
(850810000000000024,850810000000000020,'维护渠道','/api/admin/channel/save','POST',1,0,0,3,1,0),
(850810000000000025,850810000000000020,'收发及动销','/api/admin/channel/move','POST',1,0,0,4,1,0),
(850810000000000026,850810000000000020,'识码','/api/admin/channel/trace','POST',1,0,0,5,1,0),
(850810000000000027,850810000000000020,'异常核查','/api/admin/channel/note','POST',1,0,0,6,1,0);
INSERT INTO base_permission_api (Id,PermissionId,ApiId) VALUES
(850810000000000031,850810000000000002,850810000000000021),
(850810000000000032,850810000000000003,850810000000000022),
(850810000000000033,850810000000000004,850810000000000023),
(850810000000000034,850810000000000005,850810000000000024),
(850810000000000035,850810000000000006,850810000000000025),
(850810000000000036,850810000000000007,850810000000000026),
(850810000000000037,850810000000000008,850810000000000027);

INSERT INTO base_role_permission(Id,RoleId,PermissionId)
SELECT 850815000000000000+ROW_NUMBER() OVER(ORDER BY r.Id,p.Id),r.Id,p.Id
FROM base_role r JOIN base_permission p ON p.Id BETWEEN 850810000000000001 AND 850810000000000008
WHERE r.Id IN (850804000000000001,850804000000000002,850804000000000004,850804000000000005,850804000000000007,850804000000000008)
AND (p.Id IN (850810000000000001,850810000000000002,850810000000000003,850810000000000004,850810000000000007)
 OR r.Id=850804000000000001 OR (p.Id=850810000000000008 AND r.Id=850804000000000005)
 OR (p.Id=850810000000000006 AND r.Id=850804000000000002));
COMMIT;
