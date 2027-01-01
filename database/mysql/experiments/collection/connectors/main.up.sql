-- Data-side, separate main database. ACL is provisioned by the trusted composition root.
CREATE TABLE int_c02_access (
 tenant varchar(40),org varchar(40),company int,source varchar(12),instance varchar(64),
 consumer varchar(40),actor varchar(40),capability varchar(16),
 PRIMARY KEY(tenant,org,company,source,instance,consumer,actor,capability)
);
CREATE TABLE std_c02_batch (
 id bigint PRIMARY KEY AUTO_INCREMENT,
 tenant varchar(40) NOT NULL,org varchar(40) NOT NULL,company int NOT NULL,source varchar(12) NOT NULL,
 instance varchar(64) NOT NULL,batch bigint NOT NULL,revision bigint NOT NULL,
 digest char(64) NOT NULL,total int NOT NULL, published_at datetime(6) NOT NULL,projected bool NOT NULL,
 done int NOT NULL DEFAULT 0,last_obj varchar(64),last_pk bigint,complete bool NOT NULL DEFAULT 0,
 UNIQUE(tenant,org,company,source,instance,batch,revision,projected), CHECK(done BETWEEN 0 AND total)
);
CREATE TABLE std_c02_line (
 job bigint, seq int, obj varchar(64) NOT NULL,pk bigint NOT NULL,
 native_key varchar(256) NOT NULL,raw_hash char(64) NOT NULL, code varchar(100),standard_id varchar(80),mapping bigint,
 reason varchar(512),fields_json json NOT NULL,
 PRIMARY KEY(job,seq), UNIQUE(job,obj,pk), FOREIGN KEY(job) REFERENCES std_c02_batch(id)
);
CREATE TABLE std_c02_cursor (
 job bigint,consumer varchar(40),ack int NOT NULL DEFAULT 0,
 PRIMARY KEY(job,consumer),FOREIGN KEY(job) REFERENCES std_c02_batch(id)
);
CREATE TABLE std_c02_receipt (
 job bigint,consumer varchar(40),seq int, actor varchar(40) NOT NULL,decision varchar(16) NOT NULL,
 reason varchar(512), request_hash char(64) NOT NULL, recorded_at datetime(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
 PRIMARY KEY(job,consumer,seq), FOREIGN KEY(job,seq) REFERENCES std_c02_line(job,seq)
);
