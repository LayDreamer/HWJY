START TRANSACTION;
INSERT INTO base_view (Id,ParentId,Name,Label,Path,Cache,Sort,Enabled,IsDeleted) VALUES (705210000000000,161227168432197,'marketing/Studio','活动配置中心','marketing/campaign210/Studio',0,80,1,0);
INSERT INTO base_permission (Id,ParentId,Label,Type,ViewId,Name,Path,Icon,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (705210000000010,161227168763974,'活动配置中心',2,705210000000000,'marketing/Studio','/platform/system/mkt-studio','ele-Flag',0,0,0,0,0,0,0,0,80,1,0);
INSERT INTO base_view (Id,ParentId,Name,Label,Path,Cache,Sort,Enabled,IsDeleted) VALUES (705210000000001,161227168432197,'marketing/Templates','活动模板管理','marketing/campaign210/Templates',0,81,1,0);
INSERT INTO base_permission (Id,ParentId,Label,Type,ViewId,Name,Path,Icon,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (705210000000011,161227168763974,'活动模板管理',2,705210000000001,'marketing/Templates','/platform/system/mkt-templates','ele-Flag',0,0,0,0,0,0,0,0,81,1,0);
INSERT INTO base_view (Id,ParentId,Name,Label,Path,Cache,Sort,Enabled,IsDeleted) VALUES (705210000000002,161227168432197,'marketing/History','活动历史','marketing/campaign210/History',0,82,1,0);
INSERT INTO base_permission (Id,ParentId,Label,Type,ViewId,Name,Path,Icon,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (705210000000012,161227168763974,'活动历史',2,705210000000002,'marketing/History','/platform/system/mkt-history','ele-Flag',0,0,0,0,0,0,0,0,82,1,0);
INSERT INTO base_view (Id,ParentId,Name,Label,Path,Cache,Sort,Enabled,IsDeleted) VALUES (705210000000003,161227168432197,'marketing/Progress','活动进程','marketing/campaign210/Progress',0,83,1,0);
INSERT INTO base_permission (Id,ParentId,Label,Type,ViewId,Name,Path,Icon,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (705210000000013,161227168763974,'活动进程',2,705210000000003,'marketing/Progress','/platform/system/mkt-progress','ele-Flag',0,0,0,0,0,0,0,0,83,1,0);
INSERT INTO base_view (Id,ParentId,Name,Label,Path,Cache,Sort,Enabled,IsDeleted) VALUES (705210000000004,161227168432197,'marketing/Openings','开瓶明细','marketing/campaign210/Openings',0,84,1,0);
INSERT INTO base_permission (Id,ParentId,Label,Type,ViewId,Name,Path,Icon,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (705210000000014,161227168763974,'开瓶明细',2,705210000000004,'marketing/Openings','/platform/system/mkt-openings','ele-Flag',0,0,0,0,0,0,0,0,84,1,0);
INSERT INTO base_permission (Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (705210000000020,705210000000010,'范围','api:admin:campaign-ops:scope',3,0,0,0,0,0,0,0,0,0,1,0);
INSERT INTO base_api (Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted)
VALUES (705210000000040,373083895201861,'范围','/api/admin/campaign-ops/scope','GET',1,0,0,0,1,0);
INSERT INTO base_permission_api (Id,PermissionId,ApiId) VALUES (705210000000060,705210000000020,705210000000040);
INSERT INTO base_permission (Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (705210000000021,705210000000010,'列表','api:admin:campaign-ops:list',3,0,0,0,0,0,0,0,0,1,1,0);
INSERT INTO base_api (Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted)
VALUES (705210000000041,373083895201861,'列表','/api/admin/campaign-ops/list','POST',1,0,0,1,1,0);
INSERT INTO base_permission_api (Id,PermissionId,ApiId) VALUES (705210000000061,705210000000021,705210000000041);
INSERT INTO base_permission (Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (705210000000022,705210000000010,'详情','api:admin:campaign-ops:detail',3,0,0,0,0,0,0,0,0,2,1,0);
INSERT INTO base_api (Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted)
VALUES (705210000000042,373083895201861,'详情','/api/admin/campaign-ops/detail','POST',1,0,0,2,1,0);
INSERT INTO base_permission_api (Id,PermissionId,ApiId) VALUES (705210000000062,705210000000022,705210000000042);
INSERT INTO base_permission (Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (705210000000023,705210000000010,'试算试扫','api:admin:campaign-ops:trial',3,0,0,0,0,0,0,0,0,3,1,0);
INSERT INTO base_api (Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted)
VALUES (705210000000043,373083895201861,'试算试扫','/api/admin/campaign-ops/trial','POST',1,0,0,3,1,0);
INSERT INTO base_permission_api (Id,PermissionId,ApiId) VALUES (705210000000063,705210000000023,705210000000043);
INSERT INTO base_permission (Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (705210000000024,705210000000010,'配置','api:admin:campaign-ops:edit',3,0,0,0,0,0,0,0,0,4,1,0);
INSERT INTO base_api (Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted)
VALUES (705210000000044,373083895201861,'配置','/api/admin/campaign-ops/edit','POST',1,0,0,4,1,0);
INSERT INTO base_permission_api (Id,PermissionId,ApiId) VALUES (705210000000064,705210000000024,705210000000044);
INSERT INTO base_permission (Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (705210000000025,705210000000013,'复核','api:admin:campaign-ops:review',3,0,0,0,0,0,0,0,0,5,1,0);
INSERT INTO base_api (Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted)
VALUES (705210000000045,373083895201861,'复核','/api/admin/campaign-ops/review','POST',1,0,0,5,1,0);
INSERT INTO base_permission_api (Id,PermissionId,ApiId) VALUES (705210000000065,705210000000025,705210000000045);
INSERT INTO base_permission (Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (705210000000026,705210000000013,'发布','api:admin:campaign-ops:release',3,0,0,0,0,0,0,0,0,6,1,0);
INSERT INTO base_api (Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted)
VALUES (705210000000046,373083895201861,'发布','/api/admin/campaign-ops/release','POST',1,0,0,6,1,0);
INSERT INTO base_permission_api (Id,PermissionId,ApiId) VALUES (705210000000066,705210000000026,705210000000046);
INSERT INTO base_permission (Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (705210000000027,705210000000013,'模拟参与','api:admin:campaign-ops:scan',3,0,0,0,0,0,0,0,0,7,1,0);
INSERT INTO base_api (Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted)
VALUES (705210000000047,373083895201861,'模拟参与','/api/admin/campaign-ops/scan','POST',1,0,0,7,1,0);
INSERT INTO base_permission_api (Id,PermissionId,ApiId) VALUES (705210000000067,705210000000027,705210000000047);
INSERT INTO base_permission (Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (705210000000028,705210000000014,'开瓶事实','api:admin:campaign-ops:facts',3,0,0,0,0,0,0,0,0,8,1,0);
INSERT INTO base_api (Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted)
VALUES (705210000000048,373083895201861,'开瓶事实','/api/admin/campaign-ops/facts','POST',1,0,0,8,1,0);
INSERT INTO base_permission_api (Id,PermissionId,ApiId) VALUES (705210000000068,705210000000028,705210000000048);
INSERT INTO base_permission (Id,ParentId,Label,Code,Type,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (705210000000029,705210000000014,'模拟履约','api:admin:campaign-ops:fulfill',3,0,0,0,0,0,0,0,0,9,1,0);
INSERT INTO base_api (Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted)
VALUES (705210000000049,373083895201861,'模拟履约','/api/admin/campaign-ops/fulfill','POST',1,0,0,9,1,0);
INSERT INTO base_permission_api (Id,PermissionId,ApiId) VALUES (705210000000069,705210000000029,705210000000049);
COMMIT;
