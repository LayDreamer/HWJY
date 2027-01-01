-- LINK-03. Platform only, after channel and platform.sql. No default grants.
CREATE TABLE mkt_link_mandate (
 user_id BIGINT NOT NULL, org BIGINT NOT NULL, subject_id BIGINT NOT NULL,
 owner_id BIGINT NOT NULL, role_id BIGINT NOT NULL, duty VARCHAR(24) NOT NULL,
 starts DATETIME(6) NOT NULL, expires DATETIME(6) NOT NULL, enabled BOOLEAN NOT NULL DEFAULT FALSE,
 PRIMARY KEY(user_id,org), INDEX ix_mandate_subject(org,subject_id,owner_id),
 CHECK(org>0 AND subject_id>0 AND user_id>0 AND owner_id>0 AND role_id>0 AND starts<expires),
 CHECK(duty IN ('owner','delegate','finance','region','sales','warehouse')),
 CHECK((duty='owner')=(owner_id=user_id))
);
