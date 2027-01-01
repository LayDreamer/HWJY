-- Run offline before fixtures only. Never discard business, grant or audit rows.
CREATE TEMPORARY TABLE ur_empty_guard(n BIGINT NOT NULL CHECK(n=0));
INSERT INTO ur_empty_guard SELECT DATABASE()<>'hwjy_a04_main';
INSERT INTO ur_empty_guard SELECT (SELECT COUNT(*) FROM std_ur_line)+(SELECT COUNT(*) FROM std_ur_event)
 +(SELECT COUNT(*) FROM std_ur_command)+(SELECT COUNT(*) FROM std_ur_scope)
 +(SELECT COUNT(*) FROM base_role_permission WHERE PermissionId BETWEEN 740403000000100 AND 740403000000110);
DROP TEMPORARY TABLE ur_empty_guard;
START TRANSACTION;
DELETE FROM base_permission_api WHERE Id BETWEEN 740403000000301 AND 740403000000310 AND PermissionId=Id-200 AND ApiId=Id-100;
DELETE FROM base_api WHERE ParentId=740403000000200 AND Id BETWEEN 740403000000201 AND 740403000000210 AND Path LIKE '/api/admin/unit-review/%';
DELETE FROM base_api WHERE Id=740403000000200 AND Path='unit-review';
DELETE FROM base_permission WHERE ParentId=740403000000100 AND Id BETWEEN 740403000000101 AND 740403000000110 AND Code LIKE 'api:admin:unit-review:%';
DELETE FROM base_permission WHERE Id=740403000000100 AND ViewId=740403000000099;
DELETE FROM base_view WHERE Id=740403000000099 AND Path='g1/unit-review/index';
COMMIT;
DROP TABLE std_ur_event, std_ur_line, std_ur_command, std_ur_scope;
