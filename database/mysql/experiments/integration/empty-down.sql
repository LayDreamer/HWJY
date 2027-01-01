-- Only after verifying no business records or bindings exist and retiring the dedicated runtime.
DROP TABLE mkt_link_review;
DROP TABLE mkt_link_basis;
DROP TABLE mkt_link_grant;
ALTER TABLE mkt02_member DROP FOREIGN KEY mkt02_member_ibfk_1, DROP CHECK ck_link_owner,
 DROP COLUMN subject_id, MODIFY org INT NOT NULL DEFAULT 602, ADD CONSTRAINT mkt02_member_chk_1 CHECK(org=602);
DROP TABLE mkt_link_scope;
