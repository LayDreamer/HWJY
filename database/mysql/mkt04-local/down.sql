-- HWJY-MKT-BATCH-04 / 20261231.704, stop writers and abort on first error.
-- Run in the isolated engagement partition after mkt02-local. No data rewrite.
CREATE TEMPORARY TABLE m04_guard(ok INT NOT NULL CHECK(ok=1));
INSERT INTO m04_guard SELECT DATABASE()='hwjy_i01' AND
 EXISTS(SELECT 1 FROM information_schema.statistics WHERE table_schema=DATABASE()
 AND table_name='mkt02_entry' AND non_unique=0 GROUP BY index_name
 HAVING GROUP_CONCAT(column_name ORDER BY seq_in_index)='campaign,physical');
-- Retain all data. Stop if any order now requires more than one entry.
INSERT INTO m04_guard SELECT NOT EXISTS(SELECT 1 FROM mkt02_entry GROUP BY campaign,order_no HAVING COUNT(*)>1);
ALTER TABLE mkt02_entry ADD UNIQUE INDEX campaign_2(campaign,order_no),
 DROP INDEX ux_m04_legacy, DROP INDEX ix_m04_order;
DROP TEMPORARY TABLE m04_guard;
