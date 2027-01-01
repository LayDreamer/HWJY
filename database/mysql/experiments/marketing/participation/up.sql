-- HWJY-MKT-BATCH-04 / 20261231.704, stop writers and abort on first error.
-- Run in the isolated engagement partition after mkt02-local. No data rewrite.
CREATE TEMPORARY TABLE m04_guard(ok INT NOT NULL CHECK(ok=1));
INSERT INTO m04_guard SELECT DATABASE()='hwjy_i01' AND
 EXISTS(SELECT 1 FROM information_schema.statistics WHERE table_schema=DATABASE()
 AND table_name='mkt02_entry' AND non_unique=0 GROUP BY index_name
 HAVING GROUP_CONCAT(column_name ORDER BY seq_in_index)='campaign,physical');
INSERT INTO m04_guard SELECT COUNT(*)=1 FROM (
 SELECT index_name FROM information_schema.statistics WHERE table_schema=DATABASE()
 AND table_name='mkt02_entry' AND non_unique=0 AND index_name='campaign_2'
 GROUP BY index_name HAVING GROUP_CONCAT(column_name ORDER BY seq_in_index)='campaign,order_no'
) original;
ALTER TABLE mkt02_entry DROP INDEX campaign_2,
 ADD UNIQUE INDEX ux_m04_legacy(campaign, (IF(LEFT(order_no,3)='ML-' AND CHAR_LENGTH(order_no)=32,NULL,order_no))),
 ADD INDEX ix_m04_order(order_no,campaign,id);
DROP TEMPORARY TABLE m04_guard;
