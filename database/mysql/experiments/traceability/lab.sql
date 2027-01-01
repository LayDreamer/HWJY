-- Explicit local fixtures only. Not a production seed.
INSERT INTO base_org(Id,ParentId,Name,Code,MemberCount,Enabled,Sort,IsDeleted) VALUES
(73031001,0,'模拟甲组织','CT-A',4,1,1,0),(73031002,0,'模拟乙组织','CT-B',1,1,2,0);
INSERT INTO base_role(Id,ParentId,Name,Code,Type,DataScope,Hidden,Sort,IsDeleted) VALUES
(73031011,0,'追溯联验岗','CT-LAB',2,3,0,1,0),(73031012,0,'追溯查询岗','CT-READ',2,3,0,2,0);
INSERT INTO base_view(Id,ParentId,Name,Label,Path,Cache,Sort,Enabled,IsDeleted) VALUES
(73031021,161227168432197,'marketing/codeTrace/trace','双码追溯','marketing/codeTrace/trace/index',0,93,1,0),
(73031022,161227168432197,'marketing/codeTrace/cases','异常码核查','marketing/codeTrace/cases/index',0,94,1,0);
INSERT INTO base_permission(Id,ParentId,Label,Code,Type,ViewId,Name,Path,Icon,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted) VALUES
(73031030,161227168497733,'营销',NULL,1,NULL,NULL,'/platform/marketing','ele-Connection',0,0,0,0,0,0,0,0,92,1,0),
(73031031,73031030,'双码追溯',NULL,2,73031021,'marketing/codeTrace/trace','/platform/marketing/trace','ele-Search',0,0,0,0,0,0,0,0,1,1,0),
(73031032,73031030,'异常码核查',NULL,2,73031022,'marketing/codeTrace/cases','/platform/marketing/cases','ele-Tickets',0,0,0,0,0,0,0,0,2,1,0),
(73031100,73031031,'读取追溯范围','api:admin:code-trace:scope',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,0,1,0),
(73031101,73031031,'双码识别','api:admin:code-trace:resolve',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,1,1,0),
(73031102,73031032,'核查列表','api:admin:code-trace:list',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,2,1,0),
(73031103,73031032,'工单详情','api:admin:code-trace:detail',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,3,1,0),
(73031104,73031032,'新建核查','api:admin:code-trace:open',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,4,1,0),
(73031105,73031032,'追加证据','api:admin:code-trace:supplement',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,5,1,0),
(73031106,73031032,'提交结论','api:admin:code-trace:submit',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,6,1,0),
(73031107,73031032,'退回补证','api:admin:code-trace:return',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,7,1,0),
(73031108,73031032,'独立复核','api:admin:code-trace:review',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,8,1,0),
(73031109,73031032,'核对映射回执','api:admin:code-trace:adopt',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,9,1,0),
(73031110,73031032,'业务重验','api:admin:code-trace:recheck',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,10,1,0),
(73031111,73031032,'登记更正回执','api:admin:code-trace:correct',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,11,1,0),
(73031112,73031032,'关联异议','api:admin:code-trace:appeal',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,12,1,0),
(73031113,73031031,'活动场景','api:admin:code-trace:M03',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,13,1,0),
(73031114,73031031,'出库场景','api:admin:code-trace:M06',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,14,1,0),
(73031115,73031031,'盘点场景','api:admin:code-trace:M08',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,15,1,0),
(73031116,73031031,'生产场景','api:admin:code-trace:P11',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,16,1,0),
(73031117,73031031,'微信场景','api:admin:code-trace:Wechat',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,17,1,0);
INSERT INTO base_api(Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted) VALUES
(73031199,373083895201861,'双码追溯','code-trace',NULL,1,0,0,92,1,0),
(73031200,73031199,'读取追溯范围','/api/admin/code-trace/scope','POST',1,0,0,0,1,0),
(73031201,73031199,'双码识别','/api/admin/code-trace/resolve','POST',1,0,0,1,1,0),
(73031202,73031199,'核查列表','/api/admin/code-trace/list','POST',1,0,0,2,1,0),
(73031203,73031199,'工单详情','/api/admin/code-trace/detail','POST',1,0,0,3,1,0),
(73031204,73031199,'工单操作','/api/admin/code-trace/execute','POST',1,0,0,4,1,0),
(73031205,73031199,'场景识别','/api/admin/code-trace/identify','POST',1,0,0,5,1,0);
INSERT INTO base_permission_api(Id,PermissionId,ApiId) VALUES
(73031300,73031100,73031200),
(73031301,73031101,73031201),
(73031302,73031102,73031202),
(73031303,73031103,73031203),
(73031304,73031104,73031204),
(73031305,73031105,73031204),
(73031306,73031106,73031204),
(73031307,73031107,73031204),
(73031308,73031108,73031204),
(73031309,73031109,73031204),
(73031310,73031110,73031204),
(73031311,73031111,73031204),
(73031312,73031112,73031204),
(73031313,73031113,73031205),
(73031314,73031114,73031205),
(73031315,73031115,73031205),
(73031316,73031116,73031205),
(73031317,73031117,73031205);
INSERT INTO base_role_permission(Id,RoleId,PermissionId)
SELECT 730310000000000+Id,73031011,Id FROM base_permission
WHERE Id IN(161227168497733,73031030,73031031,73031032) OR Id BETWEEN 73031100 AND 73031117 OR Path='/platform/workbench';
INSERT INTO base_role_permission(Id,RoleId,PermissionId)
SELECT 730320000000000+Id,73031012,Id FROM base_permission
WHERE Id IN(161227168497733,73031030,73031031,73031032) OR Id BETWEEN 73031100 AND 73031103 OR Path='/platform/workbench';
