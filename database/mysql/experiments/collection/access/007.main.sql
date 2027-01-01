-- Forward-only after admitting a new approval. Preserve R1 effective numbers.
CREATE TABLE mdm_nd_effect (
 revision BIGINT AUTO_INCREMENT PRIMARY KEY, application BIGINT NOT NULL UNIQUE,
 FOREIGN KEY(application) REFERENCES mdm_nd_link(id)
);
INSERT INTO mdm_nd_effect(revision,application) SELECT id,id FROM mdm_nd_link WHERE valid_from IS NOT NULL ORDER BY id;
CREATE TABLE int_nd_duty (
 org_id BIGINT NOT NULL, actor BIGINT NOT NULL, duty ENUM('operate','review') NOT NULL,
 PRIMARY KEY(org_id,actor)
);
CREATE TABLE int_nd_policy (
 alias_name VARCHAR(20) PRIMARY KEY, org_id BIGINT NOT NULL, instance_name VARCHAR(64) NOT NULL,
 company_id INT NOT NULL, revision INT NOT NULL, enabled BOOL NOT NULL, minimum_version INT NOT NULL,
 UNIQUE(org_id,instance_name,company_id), CHECK(revision>0)
);
CREATE TABLE int_nd_roster (
 alias_name VARCHAR(20) NOT NULL, object_id BIGINT NOT NULL, row_id BIGINT NOT NULL,
 revision INT NOT NULL, allowed BOOL NOT NULL, actor BIGINT NOT NULL, basis VARCHAR(80) NOT NULL,
 recorded_at DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
 PRIMARY KEY(alias_name,object_id,row_id,revision), INDEX ix_nd_policy(alias_name,revision),
 CHECK(row_id>0), FOREIGN KEY(alias_name) REFERENCES int_nd_policy(alias_name)
);
CREATE TABLE int_nd_plan (
 alias_name VARCHAR(20) NOT NULL, object_id BIGINT NOT NULL, profile_version INT NOT NULL,
 result VARCHAR(240) NOT NULL, checked_at DATETIME(6) NOT NULL, PRIMARY KEY(alias_name,object_id)
);
ALTER TABLE int_nd_task ADD COLUMN policy_revision INT NOT NULL DEFAULT 1;
INSERT INTO int_nd_setting VALUES ('bulk',1,500,30,2,4);
INSERT INTO int_nd_access VALUES(726122800001003,726122800001001,'bulk','Capacity-Product',9409);
INSERT INTO int_nd_policy SELECT DISTINCT alias_name,org_id,instance_name,company_id,1,1,0 FROM int_nd_access;
INSERT INTO int_nd_duty VALUES (726122800001001,726122800002001,'operate'),(726122800001001,726122800002002,'review');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('flow',440,1,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('b_flow',540,1,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('events',429,3100000001,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('b_events',529,3100000001,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('events',429,3100000002,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('b_events',529,3100000002,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('events',429,3100000003,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('b_events',529,3100000003,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('events',429,3100000004,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('b_events',529,3100000004,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('redeem',430,1,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('b_redeem',530,1,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('redeem',430,2,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('b_redeem',530,2,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('redeem',431,1,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('b_redeem',531,1,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('redeem',432,1,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('b_redeem',532,1,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('redeem',433,1,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('b_redeem',533,1,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('redeem',433,2,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('b_redeem',533,2,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('redeem',434,1,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('b_redeem',534,1,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('redeem',434,2,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('b_redeem',534,2,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('redeem',435,1,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('b_redeem',535,1,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('redeem',435,2,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('b_redeem',535,2,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('redeem',436,1,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('b_redeem',536,1,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('redeem',436,2,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('b_redeem',536,2,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('redeem',436,3,1,1,0,'LOCAL-R1');
INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('b_redeem',536,3,1,1,0,'LOCAL-R1');
