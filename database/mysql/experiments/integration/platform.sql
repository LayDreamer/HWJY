-- LINK-01-P. Dedicated channel candidate. Assignments are provisioned separately.
START TRANSACTION;
INSERT INTO base_permission (Id,ParentId,Label,Code,Type,ViewId,Name,Path,Icon,Hidden,Opened,NewWindow,External,IsKeepAlive,IsAffix,IsIframe,IsSystem,Sort,Enabled,IsDeleted)
VALUES (850816000000000001,850810000000000001,'权益联核','api:admin:integration:execute',3,NULL,NULL,NULL,NULL,0,0,0,0,0,0,0,0,7,1,0);
INSERT INTO base_api (Id,ParentId,Label,Path,HttpMethods,EnabledLog,EnabledParams,EnabledResult,Sort,Enabled,IsDeleted)
VALUES (850816000000000002,850810000000000020,'权益联核','/api/admin/integration/execute','POST',1,0,0,7,1,0);
INSERT INTO base_permission_api (Id,PermissionId,ApiId) VALUES(850816000000000003,850816000000000001,850816000000000002);
COMMIT;
