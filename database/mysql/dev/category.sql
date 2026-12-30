CREATE TABLE pub_g0_category (
  Id bigint NOT NULL PRIMARY KEY,
  SubjectId bigint NOT NULL,
  OrgId bigint NOT NULL,
  Code varchar(32) NOT NULL,
  Name varchar(60) NOT NULL,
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
  UNIQUE KEY ux_g0_category (SubjectId,OrgId,Code),
  KEY ix_g0_owner (SubjectId,OrgId,CreatedUserId,Id),
  CHECK (Revision > 0 AND OrgId > 0 AND CHAR_LENGTH(TRIM(Name)) > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
CREATE TABLE pub_g0_command (
  RequestId char(64) CHARACTER SET ascii PRIMARY KEY,
  Digest char(64) CHARACTER SET ascii NOT NULL,
  CategoryId bigint NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

START TRANSACTION;
INSERT INTO base_view (Id,ParentId,Name,Label,Path,Cache,Sort,Enabled,IsDeleted)
VALUES (726122700000001,161227168432197,'g0/category','商品分类验证','g0/category/index',0,90,1,0);
INSERT INTO base_permission (Id,ParentId,Label,Code,Type,ViewId,Name,Path,Icon,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (726122700000010,161227168763974,'商品分类验证',NULL,2,726122700000001,'g0/category','/platform/system/g0-category','ele-Collection',0,0,0,0,0,0,0,0,90,1,0),
(726122700000020,726122700000010,'列表','api:admin:category:get-page',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,0,1,0),
(726122700000021,726122700000010,'详情','api:admin:category:get',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,1,1,0),
(726122700000022,726122700000010,'新增','api:admin:category:add',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,2,1,0),
(726122700000023,726122700000010,'修改','api:admin:category:update',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,3,1,0),
(726122700000024,726122700000010,'停用','api:admin:category:disable',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,4,1,0);
INSERT INTO base_api (Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted)
VALUES (726122700000030,373083895201861,'商品分类验证','category',NULL,1,0,0,90,1,0),
(726122700000040,726122700000030,'列表','/api/admin/category/get-page','GET',1,0,0,0,1,0),
(726122700000041,726122700000030,'详情','/api/admin/category/get','GET',1,0,0,1,1,0),
(726122700000042,726122700000030,'新增','/api/admin/category/add','POST',1,0,0,2,1,0),
(726122700000043,726122700000030,'修改','/api/admin/category/update','POST',1,0,0,3,1,0),
(726122700000044,726122700000030,'停用','/api/admin/category/disable','POST',1,0,0,4,1,0);
INSERT INTO base_permission_api (Id,PermissionId,ApiId) VALUES
(726122700000050,726122700000020,726122700000040),
(726122700000051,726122700000021,726122700000041),
(726122700000052,726122700000022,726122700000042),
(726122700000053,726122700000023,726122700000043),
(726122700000054,726122700000024,726122700000044);
COMMIT;
