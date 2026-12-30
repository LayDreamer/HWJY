CREATE TEMPORARY TABLE nd_rollback_guard (n BIGINT CHECK(n=0));
INSERT INTO nd_rollback_guard SELECT (SELECT COUNT(*) FROM std_nd_fact)+(SELECT COUNT(*) FROM mdm_nd_link)+(SELECT COUNT(*) FROM int_nd_command)+(SELECT COUNT(*) FROM int_nd_task);
DROP TEMPORARY TABLE nd_rollback_guard;
-- Empty upgrade rehearsal only. A populated installation must be retained for recovery.
START TRANSACTION;
DELETE FROM base_role_permission WHERE PermissionId BETWEEN 726122900000020 AND 726122900000110 AND RoleId IN (726122800001003,726122800001004);
DELETE FROM base_permission_api WHERE Id BETWEEN 726122900000300 AND 726122900000309;
DELETE FROM base_api WHERE Id BETWEEN 726122900000200 AND 726122900000209;
DELETE FROM base_permission WHERE Id BETWEEN 726122900000100 AND 726122900000110;
DELETE FROM base_permission WHERE Id=726122900000020;
DELETE FROM base_view WHERE Id=726122900000010;
COMMIT;
DROP TABLE int_nd_setting,mdm_nd_link,int_nd_command,int_nd_task,std_nd_fact;
