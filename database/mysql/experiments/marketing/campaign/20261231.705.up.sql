-- Candidate lab only. Separate from A06 to prevent legacy deserialization or release of v2 snapshots.
CREATE TABLE mkt_210_head (
 id bigint AUTO_INCREMENT PRIMARY KEY, tenant bigint NOT NULL DEFAULT 0, subject bigint NOT NULL DEFAULT 0,
 org bigint NOT NULL, kind enum('template','campaign') NOT NULL, code varchar(40) NOT NULL,
 owner bigint NOT NULL, reviewer bigint NULL, publisher bigint NULL, template bigint NULL, templateRev int NULL,
 rev int NOT NULL, stamp int NOT NULL, phase varchar(24) NOT NULL, touched datetime(6) NOT NULL,
 UNIQUE(org,code), UNIQUE(org,id), INDEX(org,kind,phase,touched), INDEX(org,template,touched),
 FOREIGN KEY(org,template) REFERENCES mkt_210_head(org,id),
 CHECK(tenant=0 AND subject=0 AND org>0 AND stamp>0 AND rev>0),
 CHECK(owner<>reviewer AND owner<>publisher AND reviewer<>publisher)
) ENGINE=InnoDB;
CREATE TABLE mkt_210_revision (
 id bigint NOT NULL, rev int NOT NULL, body json NOT NULL, actor bigint NOT NULL, created datetime(6) NOT NULL,
 PRIMARY KEY(id,rev), FOREIGN KEY(id) REFERENCES mkt_210_head(id)
) ENGINE=InnoDB;
CREATE TABLE mkt_210_event (
 seq bigint AUTO_INCREMENT PRIMARY KEY, org bigint NOT NULL, id bigint NOT NULL, rev int NOT NULL,
 actor bigint NOT NULL, requestId char(36) NOT NULL, digest char(64) NOT NULL, trace varchar(100) NOT NULL,
 op varchar(24) NOT NULL, prior varchar(24) NOT NULL, phase varchar(24) NOT NULL, reason varchar(240) NOT NULL,
 receipt json NOT NULL, created datetime(6) NOT NULL, UNIQUE(org,actor,requestId), INDEX(org,id,op,created),
 FOREIGN KEY(org,id) REFERENCES mkt_210_head(org,id), FOREIGN KEY(id,rev) REFERENCES mkt_210_revision(id,rev)
) ENGINE=InnoDB;
CREATE TABLE mkt_210_evidence (
 org bigint NOT NULL, product bigint NOT NULL, batch varchar(32) NOT NULL, physical varchar(40) NOT NULL,
 region varchar(32) NOT NULL,dealer varchar(32) NOT NULL, shop varchar(32) NOT NULL, origin varchar(32) NOT NULL,
 verdict varchar(32) NOT NULL, PRIMARY KEY(org,physical), INDEX(org,product,batch,verdict)
) ENGINE=InnoDB;
CREATE TABLE mkt_210_fact (
 seq bigint AUTO_INCREMENT PRIMARY KEY, org bigint NOT NULL,id bigint NOT NULL,rev int NOT NULL,
 physical varchar(40) NOT NULL, member varchar(64) NOT NULL, entry varchar(16) NOT NULL,
 prize varchar(24) NOT NULL, cents int NOT NULL, quantity int NOT NULL, created datetime(6) NOT NULL,
 UNIQUE(id,physical), INDEX(org,created), INDEX(id,member,created), INDEX(id,prize),
 FOREIGN KEY(org,id) REFERENCES mkt_210_head(org,id), FOREIGN KEY(id,rev) REFERENCES mkt_210_revision(id,rev),
 FOREIGN KEY(org,physical) REFERENCES mkt_210_evidence(org,physical), CHECK(cents>=0 AND quantity>=0)
) ENGINE=InnoDB;
CREATE TABLE mkt_210_fulfillment (
 fact bigint NOT NULL, op enum('claim','redeem','pay') NOT NULL, created datetime(6) NOT NULL,
 PRIMARY KEY(fact,op), FOREIGN KEY(fact) REFERENCES mkt_210_fact(seq)
) ENGINE=InnoDB;
