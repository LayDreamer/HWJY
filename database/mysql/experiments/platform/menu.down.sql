-- Run only after detaching all grants and checking the installed checksum.
START TRANSACTION;
SET @clear=(SELECT COUNT(*)=0 FROM base_role_permission WHERE PermissionId BETWEEN 850820000000000001 AND 850820000000000021);
DELETE FROM base_permission_api WHERE @clear AND Id BETWEEN 850820000000000202 AND 850820000000000221
 AND PermissionId=Id-200 AND ApiId IN (850820000000000101,850816000000000002);
DELETE FROM base_permission WHERE @clear AND Id BETWEEN 850820000000000002 AND 850820000000000021 AND ParentId=850820000000000001 AND Code LIKE 'api:admin:integration:%';
DELETE FROM base_permission WHERE @clear AND Id=850820000000000001 AND Path='/marketing/workspace';
DELETE FROM base_api WHERE @clear AND Id=850820000000000101 AND Path='/api/admin/integration/scope';
DELETE FROM base_view WHERE @clear AND Id=850820000000000100 AND Path='marketing/workspace/index';
COMMIT;
