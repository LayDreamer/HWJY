-- Isolated lab only. Requires dev-main + LocalSeed. No warehouse or finance table grants.
CREATE TABLE mkt_st_source (
  OrgId bigint NOT NULL, SubjectId bigint NOT NULL, Ledger varchar(48) NOT NULL,
  Category varchar(24) NOT NULL, Period char(7) NOT NULL, SourceVersion varchar(128) NOT NULL,
  Authority varchar(40) NOT NULL, CutoffUtc datetime(3) NOT NULL,
  PRIMARY KEY (OrgId,SubjectId,Ledger,Category,Period)
) ENGINE=InnoDB;

CREATE TABLE mkt_st_task (
  Id bigint PRIMARY KEY, OrgId bigint NOT NULL, SubjectId bigint NOT NULL, OwnerId bigint NOT NULL,
  BusinessKey char(64) CHARACTER SET ascii NOT NULL, Period char(7) NOT NULL, Category varchar(24) NOT NULL,
  ProductCode varchar(24) NOT NULL, Warehouse varchar(16) NOT NULL, BatchId varchar(32) NOT NULL,
  Cycle varchar(16) NOT NULL, Revision int NOT NULL, State varchar(24) NOT NULL, Payload json NOT NULL,
  UNIQUE KEY ux_st_scope (OrgId,SubjectId,BusinessKey),
  KEY ix_st_state (OrgId,SubjectId,State,Id), KEY ix_st_period (OrgId,SubjectId,Period,ProductCode,BatchId),
  CHECK (Revision>0 AND OrgId>0 AND SubjectId>0)
) ENGINE=InnoDB;

CREATE TABLE mkt_st_history (
  TaskId bigint NOT NULL, Revision int NOT NULL, Actor bigint NOT NULL,
  Action varchar(24) NOT NULL, OccurredUtc datetime(6) NOT NULL, Detail json NOT NULL,
  BatchKey char(64) CHARACTER SET ascii NULL,
  PRIMARY KEY (TaskId,Revision), UNIQUE KEY ux_st_batch (BatchKey),
  CONSTRAINT fk_st_history FOREIGN KEY (TaskId) REFERENCES mkt_st_task(Id)
) ENGINE=InnoDB;

CREATE TABLE mkt_st_receipt (
  RequestKey char(64) CHARACTER SET ascii PRIMARY KEY, Digest char(64) CHARACTER SET ascii NOT NULL,
  TaskId bigint NOT NULL, Revision int NOT NULL, Result json NOT NULL,
  KEY ix_st_receipt (TaskId,Revision), CONSTRAINT fk_st_receipt FOREIGN KEY (TaskId,Revision) REFERENCES mkt_st_history(TaskId,Revision)
) ENGINE=InnoDB;

-- A code binding is provenance for one reported count, never a movement.
CREATE TABLE mkt_st_item (
  OrgId bigint NOT NULL, SubjectId bigint NOT NULL, Period char(7) NOT NULL,
  PhysicalKey char(64) CHARACTER SET ascii NOT NULL, TaskId bigint NOT NULL,
  PRIMARY KEY (OrgId,SubjectId,Period,PhysicalKey), KEY ix_st_item (TaskId),
  CONSTRAINT fk_st_item FOREIGN KEY (TaskId) REFERENCES mkt_st_task(Id)
) ENGINE=InnoDB;

START TRANSACTION;
INSERT INTO base_view (Id,ParentId,Name,Label,Path,Cache,Sort,Enabled,IsDeleted)
VALUES (850800000000000010,161227168432197,'marketingStocktake','盘点与期初预检','marketing/stocktake/index',0,91,1,0);
INSERT INTO base_permission (Id,ParentId,Label,Code,Type,ViewId,Name,Path,Icon,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (850800000000000001,161227168763974,'盘点与期初预检',NULL,2,850800000000000010,'marketingStocktake','/marketing/stocktake','ele-Finished',0,0,0,0,0,0,0,0,91,1,0),
(850800000000000002,850800000000000001,'办理范围','api:admin:stocktake:scope',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,0,1,0),
(850800000000000003,850800000000000001,'清册','api:admin:stocktake:page',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,1,1,0),
(850800000000000004,850800000000000001,'查看','api:admin:stocktake:detail',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,2,1,0),
(850800000000000005,850800000000000001,'建任务','api:admin:stocktake:create',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,3,1,0),
(850800000000000006,850800000000000001,'填报','api:admin:stocktake:report',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,4,1,0),
(850800000000000007,850800000000000001,'核差复核','api:admin:stocktake:review',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,5,1,0),
(850800000000000008,850800000000000001,'预检','api:admin:stocktake:precheck',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,6,1,0);
INSERT INTO base_api (Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted)
VALUES (850800000000000020,373083895201861,'盘点与期初预检','stocktake',NULL,1,0,0,91,1,0),
(850800000000000021,850800000000000020,'办理范围','/api/admin/stocktake/scope','GET',1,0,0,0,1,0),
(850800000000000022,850800000000000020,'清册','/api/admin/stocktake/page','POST',1,0,0,1,1,0),
(850800000000000023,850800000000000020,'查看','/api/admin/stocktake/detail','POST',1,0,0,2,1,0),
(850800000000000024,850800000000000020,'建任务','/api/admin/stocktake/create','POST',1,0,0,3,1,0),
(850800000000000025,850800000000000020,'填报','/api/admin/stocktake/report','POST',1,0,0,4,1,0),
(850800000000000026,850800000000000020,'核差复核','/api/admin/stocktake/review','POST',1,0,0,5,1,0),
(850800000000000027,850800000000000020,'预检','/api/admin/stocktake/precheck','POST',1,0,0,6,1,0);
INSERT INTO base_permission_api (Id,PermissionId,ApiId) VALUES
(850800000000000031,850800000000000002,850800000000000021),
(850800000000000032,850800000000000003,850800000000000022),
(850800000000000033,850800000000000004,850800000000000023),
(850800000000000034,850800000000000005,850800000000000024),
(850800000000000035,850800000000000006,850800000000000025),
(850800000000000036,850800000000000007,850800000000000026),
(850800000000000037,850800000000000008,850800000000000027);
COMMIT;
