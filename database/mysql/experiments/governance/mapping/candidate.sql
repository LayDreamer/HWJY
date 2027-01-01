-- DATA01 / candidate only. Requires the G1 main tables. All time columns UTC.
CREATE TABLE mdm_d01_scope (
 tenant VARCHAR(40) NOT NULL, org VARCHAR(40) NOT NULL, revision BIGINT NOT NULL DEFAULT 0,
 PRIMARY KEY(tenant,org)
);
CREATE TABLE mdm_d01_rule (
 id BIGINT AUTO_INCREMENT PRIMARY KEY, tenant VARCHAR(40) NOT NULL, org VARCHAR(40) NOT NULL,
 kind VARCHAR(16) NOT NULL, identity_key CHAR(64) NOT NULL, target VARCHAR(80) NOT NULL,
 valid_from DATETIME(6) NOT NULL, valid_to DATETIME(6) NOT NULL, state VARCHAR(16) NOT NULL,
 maker VARCHAR(64) NOT NULL, reviewer VARCHAR(64), revision BIGINT, spec JSON NOT NULL,
 CHECK(valid_from < valid_to), UNIQUE(tenant,org,revision),
 INDEX(tenant,org,kind,identity_key,state,valid_from), INDEX(tenant,org,target)
);
CREATE TABLE std_d01_audit (
 id BIGINT AUTO_INCREMENT PRIMARY KEY, tenant VARCHAR(40) NOT NULL, org VARCHAR(40) NOT NULL,
 actor VARCHAR(64) NOT NULL, request_id CHAR(36) NOT NULL, digest CHAR(64) NOT NULL,
 action VARCHAR(24) NOT NULL, ref_id VARCHAR(80) NOT NULL, evidence VARCHAR(128) NOT NULL,
 result JSON NOT NULL, at_utc DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
 UNIQUE(tenant,org,actor,request_id), INDEX(tenant,org,action,ref_id)
);
CREATE TABLE std_d01_fact (
 id BIGINT AUTO_INCREMENT PRIMARY KEY, tenant VARCHAR(40) NOT NULL, org VARCHAR(40) NOT NULL,
 batch BIGINT NOT NULL, revision BIGINT NOT NULL, observation_no INT NOT NULL,
 source VARCHAR(16) NOT NULL, instance VARCHAR(64) NOT NULL, object_type VARCHAR(40) NOT NULL,
 row_key VARCHAR(96) NOT NULL, doc VARCHAR(96) NOT NULL, original_version VARCHAR(64) NOT NULL,
 occurred_at DATETIME(6), published_at DATETIME(6) NOT NULL, executed_at DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
 standard_id VARCHAR(80), map_version BIGINT, unit_version BIGINT, reason VARCHAR(64), issue_id BIGINT,
 input_line JSON NOT NULL, output_line JSON NOT NULL,
 UNIQUE(tenant,org,batch,revision,observation_no), INDEX(tenant,org,standard_id),
 INDEX(tenant,org,source,instance,object_type,row_key), INDEX(tenant,org,issue_id),
 INDEX(tenant,org,doc), INDEX(tenant,org,occurred_at)
);
CREATE TABLE dq_d01_case (
 issue_id BIGINT PRIMARY KEY, tenant VARCHAR(40) NOT NULL, org VARCHAR(40) NOT NULL,
 first_fact BIGINT NOT NULL, latest_fact BIGINT NOT NULL, severity VARCHAR(8) NOT NULL,
 handler VARCHAR(64), tested_fact BIGINT, last_action DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
 FOREIGN KEY(issue_id) REFERENCES dq_issue(id), INDEX(tenant,org,latest_fact)
);
CREATE TABLE std_d01_check (
 id BIGINT AUTO_INCREMENT PRIMARY KEY, tenant VARCHAR(40) NOT NULL, org VARCHAR(40) NOT NULL,
 batch BIGINT NOT NULL, revision BIGINT NOT NULL, summary JSON NOT NULL, maker VARCHAR(64) NOT NULL,
 reviewer VARCHAR(64), created_at DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
 INDEX(tenant,org,batch,revision)
);
