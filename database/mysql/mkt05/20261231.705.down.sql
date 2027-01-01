-- Empty candidate only. Reject if even one design exists. Export occupied databases first.
CREATE TEMPORARY TABLE mkt05_empty (n bigint CHECK(n=0));
INSERT INTO mkt05_empty SELECT COUNT(*) FROM mkt_210_head;
INSERT INTO mkt05_empty SELECT COUNT(*) FROM mkt_210_evidence;
DROP TABLE mkt_210_fulfillment,mkt_210_fact,mkt_210_event,mkt_210_revision,mkt_210_evidence,mkt_210_head;
DROP TEMPORARY TABLE mkt05_empty;
