-- PUB-01 isolated candidate only. Never provision default role grants.
CREATE TABLE pub_catalog_item (
  Id bigint NOT NULL PRIMARY KEY,
  SubjectId bigint NOT NULL,
  OrgId bigint NOT NULL,
  Kind varchar(8) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
  Code varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
  Name varchar(60) NOT NULL,
  Spec varchar(60) NOT NULL,
  UnitId bigint,
  Enabled bit NOT NULL,
  Revision int NOT NULL,
  CreatedUserId bigint NOT NULL,
  CreatedUserName varchar(60),
  CreatedUserRealName varchar(60),
  CreatedTime datetime(3) NOT NULL,
  ModifiedUserId bigint,
  ModifiedUserName varchar(60),
  ModifiedUserRealName varchar(60),
  ModifiedTime datetime(3),
  IsDeleted bit NOT NULL DEFAULT 0,
  UNIQUE KEY ux_pub_catalog_code (SubjectId,OrgId,Kind,Code),
  UNIQUE KEY ux_pub_catalog_local (SubjectId,OrgId,Id),
  KEY ix_pub_catalog_visible (SubjectId,OrgId,Kind,Enabled,Id),
  KEY ix_pub_catalog_owner (SubjectId,OrgId,Kind,CreatedUserId,Id),
  KEY ix_pub_catalog_unit (SubjectId,OrgId,UnitId,Enabled),
  FOREIGN KEY (SubjectId,OrgId,UnitId) REFERENCES pub_catalog_item(SubjectId,OrgId,Id),
  CHECK (Revision > 0 AND OrgId > 0 AND SubjectId >= 0 AND CHAR_LENGTH(TRIM(Name)) > 0),
  CHECK ((Kind='unit' AND UnitId IS NULL AND Spec='') OR
         (Kind='product' AND UnitId IS NOT NULL AND CHAR_LENGTH(TRIM(Spec))>0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
CREATE TABLE pub_catalog_audit (
  RequestId char(64) CHARACTER SET ascii PRIMARY KEY,
  Digest char(64) CHARACTER SET ascii NOT NULL,
  SubjectId bigint NOT NULL,
  OrgId bigint NOT NULL,
  ActorId bigint NOT NULL,
  ItemId bigint NOT NULL,
  Kind varchar(8) NOT NULL,
  Operation varchar(8) NOT NULL,
  Revision int NOT NULL,
  OccurredUtc datetime(3) NOT NULL,
  KEY ix_pub_catalog_event (SubjectId,OrgId,ItemId,Revision)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

START TRANSACTION;
INSERT INTO base_view (Id,ParentId,Name,Label,Path,Cache,Sort,Enabled,IsDeleted)
VALUES (726122930100001,161227168432197,'public/catalog','商品与单位','public/catalog/index',0,91,1,0);
INSERT INTO base_permission (Id,ParentId,Label,Code,Type,ViewId,Name,Path,Icon,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (726122930100010,161227168763974,'商品与单位',NULL,2,726122930100001,'public/catalog','/platform/system/catalog','ele-Goods',0,0,0,0,0,0,0,0,91,1,0),
(726122930100020,726122930100010,'当前组织','api:admin:catalog:scope',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,0,1,0),
(726122930100021,726122930100010,'分页','api:admin:catalog:page',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,1,1,0),
(726122930100022,726122930100010,'可选项','api:admin:catalog:options',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,2,1,0),
(726122930100023,726122930100010,'详情','api:admin:catalog:detail',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,3,1,0),
(726122930100024,726122930100010,'新增','api:admin:catalog:create',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,4,1,0),
(726122930100025,726122930100010,'编辑','api:admin:catalog:edit',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,5,1,0),
(726122930100026,726122930100010,'启用','api:admin:catalog:enable',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,6,1,0),
(726122930100027,726122930100010,'停用','api:admin:catalog:disable',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,7,1,0);
INSERT INTO base_api (Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted)
VALUES (726122930100030,373083895201861,'商品与单位','catalog',NULL,1,0,0,91,1,0),
(726122930100040,726122930100030,'当前组织','/api/admin/catalog/scope','GET',1,0,0,0,1,0),
(726122930100041,726122930100030,'分页','/api/admin/catalog/page','GET',1,0,0,1,1,0),
(726122930100042,726122930100030,'可选项','/api/admin/catalog/options','GET',1,0,0,2,1,0),
(726122930100043,726122930100030,'详情','/api/admin/catalog/detail','GET',1,0,0,3,1,0),
(726122930100044,726122930100030,'新增','/api/admin/catalog/create','POST',1,0,0,4,1,0),
(726122930100045,726122930100030,'编辑','/api/admin/catalog/edit','POST',1,0,0,5,1,0),
(726122930100046,726122930100030,'启用','/api/admin/catalog/enable','POST',1,0,0,6,1,0),
(726122930100047,726122930100030,'停用','/api/admin/catalog/disable','POST',1,0,0,7,1,0);
INSERT INTO base_permission_api (Id,PermissionId,ApiId) VALUES
(726122930100050,726122930100020,726122930100040),
(726122930100051,726122930100021,726122930100041),
(726122930100052,726122930100022,726122930100042),
(726122930100053,726122930100023,726122930100043),
(726122930100054,726122930100024,726122930100044),
(726122930100055,726122930100025,726122930100045),
(726122930100056,726122930100026,726122930100046),
(726122930100057,726122930100027,726122930100047);
COMMIT;
