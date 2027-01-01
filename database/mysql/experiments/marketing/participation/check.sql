-- HWJY-MKT-BATCH-04 / 20261231.704, stop writers and abort on first error.
-- Run in the isolated engagement partition after mkt02-local. No data rewrite.
CREATE TEMPORARY TABLE m04_guard(ok INT NOT NULL CHECK(ok=1));
INSERT INTO m04_guard SELECT DATABASE()='hwjy_i01' AND
 EXISTS(SELECT 1 FROM information_schema.statistics WHERE table_schema=DATABASE()
 AND table_name='mkt02_entry' AND non_unique=0 GROUP BY index_name
 HAVING GROUP_CONCAT(column_name ORDER BY seq_in_index)='campaign,physical');
INSERT INTO m04_guard SELECT COUNT(*)=5 FROM information_schema.statistics
 WHERE table_schema=DATABASE() AND table_name='mkt02_entry'
 AND ((index_name='ux_m04_legacy' AND non_unique=0) OR index_name='ix_m04_order');
SELECT COUNT(*) entries,COUNT(DISTINCT campaign,physical) distinct_entries FROM mkt02_entry;
SELECT COUNT(*) multi_line_groups FROM (SELECT 1 FROM mkt02_entry GROUP BY campaign,order_no HAVING COUNT(*)>1) grouped;
SELECT COUNT(*) missing_rewards FROM mkt02_entry e LEFT JOIN mkt02_reward r USING(id) WHERE e.outcome='Won' AND r.id IS NULL;
DROP TEMPORARY TABLE m04_guard;
