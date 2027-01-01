-- Run as the candidate migration user after stopping writers. Stop at the first error.
-- MySQL 8 enforces CHECK. A non-empty ledger requires restoring a matched backup.
CREATE TEMPORARY TABLE mkt_ct_empty_guard (n BIGINT NOT NULL CHECK(n=0));
INSERT INTO mkt_ct_empty_guard SELECT COUNT(*) FROM mkt_ct_case;
INSERT INTO mkt_ct_empty_guard SELECT COUNT(*) FROM mkt_ct_event;
INSERT INTO mkt_ct_empty_guard SELECT COUNT(*) FROM mkt_ct_receipt;
DROP TEMPORARY TABLE mkt_ct_empty_guard;
DROP TABLE mkt_ct_receipt, mkt_ct_event, mkt_ct_case;
