CREATE TABLE int_nd_policy_log(
 alias_name VARCHAR(20) NOT NULL,revision INT NOT NULL,actor BIGINT NOT NULL,enabled BOOL NOT NULL,
 basis VARCHAR(80) NOT NULL,at_utc DATETIME(6) NOT NULL,PRIMARY KEY(alias_name,revision)
);
UPDATE int_nd_setting SET version_no=version_no+1;
