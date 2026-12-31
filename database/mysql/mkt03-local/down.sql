-- Quiesce writers and verify identity first. Abort on first SQL error.
CREATE TEMPORARY TABLE m03_guard (n INT NOT NULL, CONSTRAINT ck_m03_empty CHECK(n=0));
INSERT INTO m03_guard SELECT EXISTS(SELECT 1 FROM mkt_m03_order)+EXISTS(SELECT 1 FROM mkt_m03_line)
 +EXISTS(SELECT 1 FROM mkt_m03_trial_rule)+EXISTS(SELECT 1 FROM mkt_m03_return_review);
DROP TEMPORARY TABLE m03_guard;
DROP TABLE mkt_m03_return_review;
DROP TABLE mkt_m03_line;
DROP TABLE mkt_m03_trial_rule;
DROP TABLE mkt_m03_order;
