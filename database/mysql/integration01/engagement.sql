-- LINK-01. Empty, dedicated engagement database only, after M02, G2 and MKT02-C1.
-- Pin the actual owner outside the legacy campaign design namespace.
ALTER TABLE mkt02_member DROP CHECK mkt02_member_chk_1,
    MODIFY org BIGINT NOT NULL, ADD subject_id BIGINT NOT NULL,
    ADD CONSTRAINT ck_link_owner CHECK (org>0 AND subject_id>0);
CREATE TABLE mkt_link_scope (
 singleton TINYINT PRIMARY KEY CHECK(singleton=1), org BIGINT NOT NULL, subject_id BIGINT NOT NULL,
 dealer VARCHAR(32) NOT NULL, shop VARCHAR(32) NOT NULL, region VARCHAR(40) NOT NULL,
 product VARCHAR(32) NOT NULL, batch VARCHAR(32) NOT NULL, mapping VARCHAR(64) NOT NULL,
 packaging VARCHAR(64) NOT NULL, unit_rule VARCHAR(64) NOT NULL, standard_id VARCHAR(96) NOT NULL,
 binding VARCHAR(32) NOT NULL UNIQUE, enabled BOOLEAN NOT NULL DEFAULT FALSE,
 UNIQUE(org,subject_id), CHECK(dealer<>shop AND mapping<>'' AND binding<>'' AND standard_id<>'')
);
ALTER TABLE mkt02_member ADD FOREIGN KEY(org,subject_id) REFERENCES mkt_link_scope(org,subject_id);
CREATE TABLE mkt_link_grant (
 user_id BIGINT NOT NULL, role_name VARCHAR(24) NOT NULL, expires DATETIME(6) NOT NULL,
 enabled BOOLEAN NOT NULL DEFAULT FALSE, PRIMARY KEY(user_id,role_name)
);
CREATE TABLE mkt_link_basis (
 sale VARCHAR(48) PRIMARY KEY, task VARCHAR(32) NOT NULL, binding VARCHAR(32) NOT NULL,
 rule_version VARCHAR(32) NOT NULL, points_per_unit INT NOT NULL, rebate_per_unit INT NOT NULL,
 used INT NOT NULL, CHECK(points_per_unit>=0 AND rebate_per_unit>=0 AND used>=0),
 FOREIGN KEY(binding) REFERENCES mkt_link_scope(binding)
);
CREATE TABLE mkt_link_review (
 sale VARCHAR(48) NOT NULL, return_doc VARCHAR(48) NOT NULL, qty INT NOT NULL CHECK(qty>0),
 digest CHAR(64) NOT NULL, rule_version VARCHAR(32) NOT NULL, actor BIGINT NOT NULL,
 request_id CHAR(36) NOT NULL, return_lines JSON NOT NULL, recorded DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
 PRIMARY KEY(sale,return_doc), FOREIGN KEY(sale) REFERENCES mkt_link_basis(sale)
);
