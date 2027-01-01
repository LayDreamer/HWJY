-- M02 local candidate only. Never include this fragment in a production manifest.
CREATE TABLE mkt_cd_head (
  Id BIGINT PRIMARY KEY, SubjectId BIGINT NOT NULL, OrgId BIGINT NOT NULL,
  Kind VARCHAR(12) NOT NULL, OwnerId BIGINT NOT NULL, Revision INT NOT NULL,
  TemplateId BIGINT NOT NULL, TemplateVersion INT NOT NULL,
  UsedCount INT NOT NULL DEFAULT 0, UpdatedAt DATETIME(6) NOT NULL,
  CHECK (SubjectId=0 AND OrgId>0 AND Revision>0 AND UsedCount>=0),
  CHECK (Kind IN ('template','plan','campaign')),
  KEY ix_cd_org (SubjectId, OrgId, Kind, UpdatedAt, Id),
  KEY ix_cd_template (SubjectId, OrgId, TemplateId, TemplateVersion)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
CREATE TABLE mkt_cd_revision (
  DesignId BIGINT NOT NULL, Revision INT NOT NULL, Name VARCHAR(64) NOT NULL,
  Status VARCHAR(12) NOT NULL, Enabled TINYINT NOT NULL, Config JSON NOT NULL,
  RuleVersion VARCHAR(20) NOT NULL, Responsibility CHAR(64) NOT NULL,
  BasisRevision INT NOT NULL, SourceId BIGINT NOT NULL, SourceRevision INT NOT NULL,
  ActorId BIGINT NOT NULL, Operation VARCHAR(16) NOT NULL, CreatedAt DATETIME(6) NOT NULL,
  PRIMARY KEY (DesignId,Revision), FOREIGN KEY (DesignId) REFERENCES mkt_cd_head(Id),
  CHECK (Status IN ('draft','pending','approved') AND Enabled IN (0,1))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
CREATE TABLE mkt_cd_grant (
  DesignId BIGINT NOT NULL, Revision INT NOT NULL, Recipient BIGINT NOT NULL,
  GrantedBy BIGINT NOT NULL, ExpiresAt DATETIME(6) NOT NULL, Revoked TINYINT NOT NULL,
  PRIMARY KEY (DesignId,Revision,Recipient),
  FOREIGN KEY (DesignId,Revision) REFERENCES mkt_cd_revision(DesignId,Revision),
  KEY ix_cd_inbox (Recipient,Revoked,ExpiresAt,DesignId,Revision)
) ENGINE=InnoDB;
CREATE TABLE mkt_cd_receipt (
  RequestId CHAR(64) CHARACTER SET ascii PRIMARY KEY, Digest CHAR(64) CHARACTER SET ascii NOT NULL,
  SubjectId BIGINT NOT NULL, OrgId BIGINT NOT NULL, ActorId BIGINT NOT NULL,
  Operation VARCHAR(16) NOT NULL, DesignId BIGINT NOT NULL, Revision INT NOT NULL,
  Recipient BIGINT NULL, CreatedAt DATETIME(6) NOT NULL,
  KEY ix_cd_audit (SubjectId,OrgId,DesignId,Revision)
) ENGINE=InnoDB;
CREATE TABLE mkt_cd_access (
  Id BIGINT PRIMARY KEY, DesignId BIGINT NOT NULL, Revision INT NOT NULL,
  ActorId BIGINT NOT NULL, ViewedAt DATETIME(6) NOT NULL, Result VARCHAR(16) NOT NULL,
  KEY ix_cd_preview (DesignId,Revision,ViewedAt)
) ENGINE=InnoDB;

START TRANSACTION;
INSERT INTO base_view(Id,ParentId,Name,Label,Path,Cache,Sort,Enabled,IsDeleted)
VALUES (726129602000001,161227168432197,'marketing/campaign-design','活动设计','marketing/campaign-design/index',0,92,1,0);
INSERT INTO base_permission(Id,ParentId,Label,Code,Type,ViewId,Name,Path,Icon,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (726129602000010,161227168763974,'活动设计',NULL,2,726129602000001,'marketing/campaign-design','/platform/system/campaign-design','ele-Present',0,0,0,0,0,0,0,0,92,1,0),
(726129602000020,726129602000010,'范围','api:admin:campaign-design:scope',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,0,1,0),
(726129602000021,726129602000010,'清单','api:admin:campaign-design:list',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,1,1,0),
(726129602000022,726129602000010,'版本','api:admin:campaign-design:detail',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,2,1,0),
(726129602000023,726129602000010,'试算','api:admin:campaign-design:trial',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,3,1,0),
(726129602000024,726129602000010,'配置','api:admin:campaign-design:edit',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,4,1,0),
(726129602000025,726129602000010,'复核','api:admin:campaign-design:review',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,5,1,0),
(726129602000026,726129602000010,'授予预览','api:admin:campaign-design:authorize',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,6,1,0),
(726129602000027,726129602000010,'预览','api:admin:campaign-design:preview',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,7,1,0),
(726129602000028,726129602000010,'收件箱','api:admin:campaign-design:inbox',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,8,1,0);
INSERT INTO base_api(Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted)
VALUES (726129602000030,373083895201861,'活动设计','campaign-design',NULL,1,0,0,92,1,0),
(726129602000040,726129602000030,'范围','/api/admin/campaign-design/scope','GET',1,0,0,0,1,0),
(726129602000041,726129602000030,'清单','/api/admin/campaign-design/list','POST',1,0,0,1,1,0),
(726129602000042,726129602000030,'版本','/api/admin/campaign-design/detail','POST',1,0,0,2,1,0),
(726129602000043,726129602000030,'试算','/api/admin/campaign-design/trial','POST',1,0,0,3,1,0),
(726129602000044,726129602000030,'配置','/api/admin/campaign-design/edit','POST',1,0,0,4,1,0),
(726129602000045,726129602000030,'复核','/api/admin/campaign-design/review','POST',1,0,0,5,1,0),
(726129602000046,726129602000030,'授予预览','/api/admin/campaign-design/authorize','POST',1,0,0,6,1,0),
(726129602000047,726129602000030,'预览','/api/admin/campaign-design/preview','POST',1,0,0,7,1,0),
(726129602000048,726129602000030,'收件箱','/api/admin/campaign-design/inbox','POST',1,0,0,8,1,0);
INSERT INTO base_permission_api(Id,PermissionId,ApiId) VALUES
(726129602000050,726129602000020,726129602000040),
(726129602000051,726129602000021,726129602000041),
(726129602000052,726129602000022,726129602000042),
(726129602000053,726129602000023,726129602000043),
(726129602000054,726129602000024,726129602000044),
(726129602000055,726129602000025,726129602000045),
(726129602000056,726129602000026,726129602000046),
(726129602000057,726129602000027,726129602000047),
(726129602000058,726129602000028,726129602000048);
INSERT INTO base_role_permission(Id,RoleId,PermissionId)
SELECT 100+Id,730602000000011,Id FROM base_permission WHERE Id IN (726129602000010,726129602000020,726129602000021,726129602000022,726129602000023,726129602000024,726129602000026,726129602000027,726129602000028);
INSERT INTO base_role_permission(Id,RoleId,PermissionId)
SELECT 200+Id,730602000000012,Id FROM base_permission WHERE Id IN (726129602000010,726129602000020,726129602000021,726129602000022,726129602000023,726129602000024,726129602000025,726129602000026,726129602000027,726129602000028);
INSERT INTO base_role_permission(Id,RoleId,PermissionId)
SELECT 300+Id,730602000000013,Id FROM base_permission WHERE Id IN (726129602000010,726129602000020,726129602000027,726129602000028);
INSERT INTO base_role_permission(Id,RoleId,PermissionId)
SELECT 400+Id,730602000000014,Id FROM base_permission WHERE Id IN (726129602000010,726129602000020,726129602000021,726129602000022,726129602000023,726129602000024,726129602000026,726129602000027,726129602000028);
COMMIT;
