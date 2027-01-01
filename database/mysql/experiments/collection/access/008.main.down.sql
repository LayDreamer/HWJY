-- Profile counters never rewind. Restore paired backups after the first change.
CREATE TEMPORARY TABLE r2_audit_guard(n INT CHECK(n=0));
INSERT INTO r2_audit_guard SELECT COUNT(*) FROM int_nd_policy_log;
INSERT INTO r2_audit_guard SELECT COUNT(*) FROM std_projection_applied;
DROP TEMPORARY TABLE r2_audit_guard;
DROP TABLE int_nd_policy_log;
