-- Synthetic published-reader contract only, in a private ODS. No changes to collector DDL.
CREATE TABLE lab_publication(
 id BIGINT PRIMARY KEY, tenant VARCHAR(40) NOT NULL, org VARCHAR(40) NOT NULL,
 source VARCHAR(16) NOT NULL, instance VARCHAR(64) NOT NULL, object_type VARCHAR(40) NOT NULL,
 source_version VARCHAR(64) NOT NULL, published_at DATETIME(6), declared INT NOT NULL, digest CHAR(64) NOT NULL,
 payload LONGTEXT NOT NULL, state VARCHAR(16) NOT NULL, UNIQUE(tenant,org,source,instance,object_type,source_version)
);
