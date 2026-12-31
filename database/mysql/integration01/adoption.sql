-- LINK-02, engagement schema only. Provision the reviewed crosswalk separately.
CREATE TABLE mkt_link_feed (
 binding VARCHAR(32) PRIMARY KEY, tenant VARCHAR(40) NOT NULL,source_org VARCHAR(40) NOT NULL,
 instance VARCHAR(64) NOT NULL,company VARCHAR(40) NOT NULL,object_id VARCHAR(32) NOT NULL,
 standard_id VARCHAR(64) NOT NULL,enabled BOOLEAN NOT NULL DEFAULT FALSE,
 FOREIGN KEY(binding) REFERENCES mkt_link_scope(binding)
);
CREATE TABLE mkt_link_adoption (
 origin CHAR(64) PRIMARY KEY,binding VARCHAR(32) NOT NULL,digest CHAR(64) NOT NULL,payload JSON NOT NULL,
 actor BIGINT NOT NULL,request_id CHAR(36) NOT NULL,recorded DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
 INDEX ix_link_receipt(binding,request_id),FOREIGN KEY(binding) REFERENCES mkt_link_feed(binding)
);
