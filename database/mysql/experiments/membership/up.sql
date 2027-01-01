-- MKT02-C1, isolated schema only. Subject 0, org 602. Never run in a shared schema.
CREATE TABLE mkt02_member(
 id varchar(40) PRIMARY KEY, person varchar(40) NOT NULL UNIQUE, source varchar(24) NOT NULL,
 active boolean NOT NULL DEFAULT 1, grade varchar(32) NOT NULL DEFAULT 'base',
 registered datetime(6) NOT NULL, org int NOT NULL DEFAULT 602 CHECK(org=602)
) ENGINE=InnoDB;
CREATE TABLE mkt02_binding(
 subject_hash char(64) PRIMARY KEY, member varchar(40) NOT NULL REFERENCES mkt02_member(id),
 app varchar(24) NOT NULL, active boolean NOT NULL, KEY ix_member(member,active)
) ENGINE=InnoDB;
CREATE TABLE mkt02_policy(
 kind varchar(16) NOT NULL, code varchar(32) NOT NULL, version int NOT NULL,
 effective datetime NOT NULL, criterion varchar(40) NOT NULL, points int NOT NULL, bps int NOT NULL,
 PRIMARY KEY(kind,code,version), UNIQUE(kind,code,effective), CHECK(points>=0 AND bps BETWEEN 0 AND 10000)
) ENGINE=InnoDB;
CREATE TABLE mkt02_release(
 campaign bigint PRIMARY KEY, revision int NOT NULL, phase varchar(16) NOT NULL,
 budget int NOT NULL, quota int NOT NULL, held int NOT NULL DEFAULT 0, spent int NOT NULL DEFAULT 0,
 issued int NOT NULL DEFAULT 0, CHECK(held>=0 AND spent>=0 AND held+spent<=budget AND issued BETWEEN 0 AND quota),
 FOREIGN KEY(campaign,revision) REFERENCES mkt_cd_revision(DesignId,Revision)
) ENGINE=InnoDB;
CREATE TABLE mkt02_entry(
 id char(32) PRIMARY KEY, campaign bigint NOT NULL, revision int NOT NULL, member varchar(40) NOT NULL,
 physical varchar(64) NOT NULL, order_no varchar(64) NOT NULL, evidence varchar(96) NOT NULL,
 grade varchar(32) NOT NULL, business_day date NOT NULL, outcome varchar(16) NOT NULL, draw int NOT NULL,
 UNIQUE(campaign,physical), UNIQUE(campaign,order_no), KEY ix_usage(campaign,member,business_day),
 FOREIGN KEY(campaign,revision) REFERENCES mkt_cd_revision(DesignId,Revision), FOREIGN KEY(member) REFERENCES mkt02_member(id)
) ENGINE=InnoDB;
CREATE TABLE mkt02_reward(
 id char(32) PRIMARY KEY, kind varchar(16) NOT NULL, cents int NOT NULL CHECK(cents>0),
 state varchar(24) NOT NULL, voucher char(32) UNIQUE, request_id char(32) UNIQUE, claimed datetime(6),
 FOREIGN KEY(id) REFERENCES mkt02_entry(id)
) ENGINE=InnoDB;
CREATE TABLE mkt02_wallet(
 owner varchar(40) PRIMARY KEY, available bigint NOT NULL DEFAULT 0, frozen bigint NOT NULL DEFAULT 0,
 redeemed bigint NOT NULL DEFAULT 0, rebate bigint NOT NULL DEFAULT 0,
 CHECK(available>=0 AND frozen>=0 AND redeemed>=0 AND rebate>=0)
) ENGINE=InnoDB;
CREATE TABLE mkt02_ledger(
 origin varchar(64) NOT NULL, step varchar(16) NOT NULL, owner varchar(40) NOT NULL,
 points bigint NOT NULL, frozen bigint NOT NULL, redeemed bigint NOT NULL, rebate bigint NOT NULL,
 basis varchar(160) NOT NULL, at_utc datetime(6) NOT NULL, PRIMARY KEY(origin,step), KEY ix_account(owner,at_utc)
) ENGINE=InnoDB;
CREATE TABLE mkt02_audit(
 seq bigint AUTO_INCREMENT PRIMARY KEY, event_id char(32) NOT NULL UNIQUE, actor varchar(40) NOT NULL,
 role_name varchar(16) NOT NULL, op varchar(20) NOT NULL, digest char(64) NOT NULL, target varchar(64) NOT NULL,
 status varchar(40) NOT NULL, result json NOT NULL, at_utc datetime(6) NOT NULL,
 KEY ix_target(target,seq), KEY ix_actor(actor,seq)
) ENGINE=InnoDB;
CREATE TABLE mkt02_projection(
 event_id char(32) PRIMARY KEY, op varchar(20) NOT NULL, result_code varchar(40) NOT NULL, processed datetime(6) NOT NULL
) ENGINE=InnoDB;
CREATE TABLE mkt02_terms(
 campaign bigint NOT NULL, revision int NOT NULL, grade varchar(32) NOT NULL, prize varchar(16) NOT NULL, bonus int NOT NULL,
 PRIMARY KEY(campaign,revision), FOREIGN KEY(campaign,revision) REFERENCES mkt_cd_revision(DesignId,Revision)
) ENGINE=InnoDB;
