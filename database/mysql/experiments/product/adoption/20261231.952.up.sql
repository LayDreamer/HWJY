START TRANSACTION;
INSERT INTO base_view(Id,ParentId,Name,Label,Path,Cache,Sort,Enabled,IsDeleted) VALUES
(726123195200001,161227168432197,'data01/ndaccess','五源接入','data01/ndaccess/index',0,90,1,0),
(726123195200002,161227168432197,'data01/ndmonitor','采集监控','data01/ndmonitor/index',0,91,1,0);
INSERT INTO base_permission (Id,ParentId,Label,Code,Type,ViewId,Name,Path,Icon,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted) VALUES
(726123195200011,726123195100010,'五源接入',NULL,2,726123195200001,'data01/ndaccess','/platform/nd/access','ele-Connection',0,0,0,0,0,0,0,0,-2,1,0),
(726123195200012,726123195100010,'采集监控',NULL,2,726123195200002,'data01/ndmonitor','/platform/nd/monitor','ele-Monitor',0,0,0,0,0,0,0,0,-1,1,0);
INSERT INTO base_role_permission (Id,RoleId,PermissionId)
 SELECT p.Id+IF(r.RoleId=726122930120001,100,200),r.RoleId,p.Id FROM base_role_permission r
 JOIN base_permission p ON p.Id IN (726123195200011,726123195200012)
 WHERE r.PermissionId=726123195100020 AND r.RoleId IN (726122930120001,726122930120003);
COMMIT;
