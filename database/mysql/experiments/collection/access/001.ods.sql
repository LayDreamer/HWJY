-- G1-02 isolated ODS. The run id is the version id. The first run of a round names its frozen input set.
CREATE TABLE int_source_object (
 id BIGINT PRIMARY KEY, source_instance_id VARCHAR(64) NOT NULL,
 database_name VARCHAR(96) NOT NULL, schema_name VARCHAR(96) NOT NULL DEFAULT '-',
 object_name VARCHAR(96) NOT NULL, object_kind VARCHAR(24) NOT NULL DEFAULT 'TABLE',
 scope_key VARCHAR(64) NOT NULL, agent VARCHAR(32) NOT NULL, projector_id VARCHAR(32) NOT NULL,
 profile_ref VARCHAR(128) NOT NULL, approval_ref VARCHAR(128) NOT NULL, profile_ver INT NOT NULL,
 schema_digest CHAR(64) NOT NULL, profile JSON NOT NULL, enabled BOOL NOT NULL DEFAULT 0,
 UNIQUE(source_instance_id,database_name,schema_name,object_name,object_kind),
 UNIQUE(agent,object_name)
);
CREATE TABLE int_checkpoint (
 source_object_id BIGINT NOT NULL, scope_key VARCHAR(64) NOT NULL,
 scope_version_id BIGINT, publish_seq BIGINT NOT NULL DEFAULT 0,
 holder_id VARCHAR(64), lease_until DATETIME(6), fencing_token BIGINT NOT NULL DEFAULT 0,
 PRIMARY KEY(source_object_id,scope_key)
);
CREATE TABLE int_run (
 id BIGINT PRIMARY KEY AUTO_INCREMENT, round_id BIGINT, source_object_id BIGINT NOT NULL,
 scope_key VARCHAR(64) NOT NULL, schedule_key VARCHAR(96) NOT NULL, profile_ver INT NOT NULL,
 schema_digest CHAR(64) NOT NULL, profile JSON NOT NULL, mapping_version BIGINT NOT NULL,
 consistency VARCHAR(32) NOT NULL DEFAULT 'InnoDB-RR', snapshot_id VARCHAR(64),
 state VARCHAR(16) NOT NULL DEFAULT 'Queued', attempt_no INT NOT NULL DEFAULT 0,
 holder_id VARCHAR(64), fencing_token BIGINT, started_at DATETIME(6), ended_at DATETIME(6), published_at DATETIME(6),
 publish_seq BIGINT, base_id BIGINT, prev_id BIGINT, row_count INT, content_digest CHAR(64),
 added INT, changed INT, absent INT, error_code VARCHAR(64),
 UNIQUE(source_object_id,scope_key,schedule_key), UNIQUE(source_object_id,scope_key,publish_seq),
 INDEX(round_id,state), INDEX(state,started_at)
);
CREATE TABLE ods_batch (
 id BIGINT PRIMARY KEY AUTO_INCREMENT, run_id BIGINT NOT NULL, attempt_no INT NOT NULL, batch_seq INT NOT NULL,
 row_count INT NOT NULL, content_digest CHAR(64) NOT NULL, state VARCHAR(16) NOT NULL,
 staged_at DATETIME(6) NOT NULL, UNIQUE(run_id,attempt_no,batch_seq)
);
CREATE TABLE ods_stage (
 batch_id BIGINT NOT NULL, row_no INT NOT NULL, run_id BIGINT NOT NULL, attempt_no INT NOT NULL,
 source_key VARCHAR(256) NOT NULL, typed_payload LONGTEXT NOT NULL, source_time VARCHAR(96),
 observed_at DATETIME(6) NOT NULL, digest CHAR(64) NOT NULL,
 PRIMARY KEY(batch_id,row_no), UNIQUE(run_id,attempt_no,source_key), CHECK(JSON_VALID(typed_payload))
);
CREATE TABLE ods_observation (
 id BIGINT PRIMARY KEY AUTO_INCREMENT, scope_version_id BIGINT NOT NULL, row_no BIGINT NOT NULL,
 source_object_id BIGINT NOT NULL, scope_key VARCHAR(64) NOT NULL, publish_seq BIGINT NOT NULL,
 source_key VARCHAR(256) NOT NULL, change_kind VARCHAR(16) NOT NULL,
 typed_payload LONGTEXT, source_time VARCHAR(96), observed_at DATETIME(6) NOT NULL, digest CHAR(64),
 UNIQUE(scope_version_id,row_no), UNIQUE(scope_version_id,source_key),
 INDEX(source_object_id,scope_key,source_key,publish_seq), INDEX(observed_at),
 CHECK(change_kind IN ('Added','Changed','AbsentObserved')), CHECK(JSON_VALID(typed_payload))
);
CREATE TABLE int_projection_work (
 id BIGINT PRIMARY KEY AUTO_INCREMENT, projector_id VARCHAR(32) NOT NULL, scope_version_id BIGINT NOT NULL,
 projector_version BIGINT NOT NULL, mapping_version BIGINT NOT NULL, subject_key VARCHAR(128) NOT NULL,
 inputs JSON NOT NULL, state VARCHAR(16) NOT NULL DEFAULT 'Pending', attempt_no INT NOT NULL DEFAULT 0,
 holder_id VARCHAR(64), fencing_token BIGINT NOT NULL DEFAULT 0, lease_until DATETIME(6), confirmed_at DATETIME(6),
 UNIQUE(projector_id,scope_version_id,projector_version,mapping_version,subject_key), INDEX(state,lease_until,id)
);
-- All reads of observations are constrained to committed versions. No stage grants to queries.
CREATE DEFINER='g1_def'@'%' SQL SECURITY DEFINER VIEW v_nd_history AS
 SELECT o.* FROM ods_observation o JOIN int_run r ON r.id=o.scope_version_id AND r.state='Published';
CREATE DEFINER='g1_def'@'%' SQL SECURITY DEFINER VIEW v_nd_last AS
 SELECT * FROM (
 SELECT h.*,ROW_NUMBER() OVER(PARTITION BY source_object_id,scope_key,source_key ORDER BY publish_seq DESC) AS rn
 FROM v_nd_history h) ranked WHERE rn=1 AND change_kind<>'AbsentObserved';

-- Agents cannot call the internal guard or supply an instance identifier.
INSERT INTO int_checkpoint(source_object_id,scope_key) VALUES(0,'CENTER');

CREATE DEFINER='g1_def'@'%' PROCEDURE sp_nd_schedule(IN instanceName VARCHAR(64), IN job VARCHAR(96), IN mapping BIGINT)
SQL SECURITY DEFINER
BEGIN
 DECLARE leader BIGINT;
 DECLARE total INT;
 DECLARE lease BIGINT;
 DECLARE EXIT HANDLER FOR SQLEXCEPTION BEGIN ROLLBACK; RESIGNAL; END;
 START TRANSACTION;
 SELECT fencing_token+1 INTO lease FROM int_checkpoint WHERE source_object_id=0 AND scope_key='CENTER' FOR UPDATE;
 UPDATE int_checkpoint SET holder_id=CONNECTION_ID(),lease_until=UTC_TIMESTAMP(6)+INTERVAL 30 SECOND,fencing_token=lease WHERE source_object_id=0;
 SELECT COUNT(*) INTO total FROM int_source_object WHERE source_instance_id=instanceName;
 IF total=0 OR job IS NULL OR job NOT REGEXP '^[a-zA-Z0-9_.-]{1,96}$' OR mapping<0 OR
    EXISTS(SELECT 1 FROM int_source_object WHERE source_instance_id=instanceName AND enabled=0) THEN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.Profile';
 END IF;
 SELECT MIN(r.id) INTO leader FROM int_run r JOIN int_source_object s ON s.id=r.source_object_id
 WHERE s.source_instance_id=instanceName AND r.schedule_key=job;
 IF leader IS NULL THEN
  INSERT INTO int_run(source_object_id,scope_key,schedule_key,profile_ver,schema_digest,profile,mapping_version)
  SELECT id,scope_key,job,profile_ver,schema_digest,profile,mapping FROM int_source_object
  WHERE source_instance_id=instanceName AND enabled=1 ORDER BY id;
  SET leader=LAST_INSERT_ID();
  UPDATE int_run r JOIN int_source_object s ON s.id=r.source_object_id SET r.round_id=leader
   WHERE s.source_instance_id=instanceName AND r.schedule_key=job AND r.round_id IS NULL;
  IF ROW_COUNT()<>total THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.Incomplete'; END IF;
 END IF;
 UPDATE int_checkpoint SET holder_id=NULL,lease_until=NULL WHERE source_object_id=0 AND fencing_token=lease
  AND holder_id=CONNECTION_ID() AND lease_until>UTC_TIMESTAMP(6);
 IF ROW_COUNT()<>1 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.ScheduleExpired'; END IF;
 COMMIT;
 SELECT leader;
END;

CREATE DEFINER='g1_def'@'%' PROCEDURE sp_nd_claim(IN job VARCHAR(96), IN worker VARCHAR(64), IN snapshotKey VARCHAR(64))
SQL SECURITY DEFINER
BEGIN
 DECLARE agentName VARCHAR(32) DEFAULT SUBSTRING_INDEX(USER(),'@',1);
 DECLARE leader, firstObject, nextToken BIGINT;
 DECLARE total INT;
 DECLARE currentState VARCHAR(16);
 DECLARE EXIT HANDLER FOR SQLEXCEPTION BEGIN ROLLBACK; RESIGNAL; END;
 SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
 START TRANSACTION;
 SELECT COUNT(*),MIN(id) INTO total,firstObject FROM int_source_object WHERE agent=agentName;
 IF total=0 OR COALESCE(LENGTH(worker),0)<8 OR COALESCE(LENGTH(snapshotKey),0)<8 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.Denied'; END IF;
 SELECT fencing_token+1 INTO nextToken FROM int_checkpoint WHERE source_object_id=firstObject FOR UPDATE;
 SELECT id,state INTO leader,currentState FROM int_run WHERE source_object_id=firstObject AND schedule_key=job FOR UPDATE;
 IF leader IS NULL OR total<>(SELECT COUNT(*) FROM int_run r JOIN int_source_object s ON s.id=r.source_object_id
     WHERE round_id=leader AND s.agent=agentName AND s.enabled=1 AND s.profile_ver=r.profile_ver
     AND s.scope_key=r.scope_key AND s.schema_digest=r.schema_digest AND s.profile=r.profile AND r.state=currentState)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.NotScheduled'; END IF;
 IF currentState<>'Published' THEN
  UPDATE int_checkpoint c JOIN int_source_object s ON s.id=c.source_object_id
   SET c.holder_id=worker,c.lease_until=UTC_TIMESTAMP(6)+INTERVAL 45 SECOND,c.fencing_token=nextToken
   WHERE s.agent=agentName AND c.scope_key=s.scope_key AND (c.lease_until IS NULL OR c.lease_until<=UTC_TIMESTAMP(6)) AND c.fencing_token<nextToken;
  IF ROW_COUNT()<>total THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.Busy'; END IF;
  UPDATE ods_batch b JOIN int_run r ON b.run_id=r.id JOIN int_source_object s ON s.id=r.source_object_id
    SET b.state='Isolated' WHERE s.agent=agentName AND b.state='Staged' AND r.state<>'Published';
  UPDATE int_run r JOIN int_source_object s ON s.id=r.source_object_id
   SET r.state='Failed',r.ended_at=UTC_TIMESTAMP(6),r.error_code='LeaseExpired'
   WHERE s.agent=agentName AND r.state='Running';
  UPDATE int_run r JOIN int_checkpoint c ON c.source_object_id=r.source_object_id AND c.scope_key=r.scope_key
   SET r.holder_id=worker,r.fencing_token=nextToken,r.snapshot_id=snapshotKey,r.attempt_no=r.attempt_no+1,
       r.started_at=UTC_TIMESTAMP(6),r.ended_at=NULL,r.error_code=NULL,r.state='Running',r.prev_id=c.scope_version_id
   WHERE r.round_id=leader;
 END IF;
 COMMIT;
 SELECT r.id,r.round_id,r.attempt_no,r.fencing_token,r.state,s.object_name,r.schema_digest,r.profile_ver,r.scope_key,
   s.source_instance_id,s.database_name,r.row_count, r.profile->>'$.ref' AS config_ref
 FROM int_run r JOIN int_source_object s ON s.id=r.source_object_id WHERE r.round_id=leader AND s.agent=agentName ORDER BY r.source_object_id;
END;

CREATE DEFINER='g1_def'@'%' PROCEDURE g1_guard(IN rid BIGINT,IN worker VARCHAR(64),IN tokenNo BIGINT,IN attempt INT,IN snap VARCHAR(64))
SQL SECURITY DEFINER
BEGIN
 DECLARE agentName VARCHAR(32) DEFAULT SUBSTRING_INDEX(USER(),'@',1);
 DECLARE total,validCount INT;
 DECLARE lockedId BIGINT;
 SELECT COUNT(*) INTO total FROM int_source_object WHERE agent=agentName;
 SELECT c.source_object_id INTO lockedId FROM int_checkpoint c JOIN int_run r
   ON c.source_object_id=r.source_object_id AND c.scope_key=r.scope_key WHERE r.id=rid AND r.round_id=rid FOR UPDATE;
 SELECT COUNT(*) INTO validCount FROM int_run r JOIN int_source_object s ON s.id=r.source_object_id
 JOIN int_checkpoint c ON c.source_object_id=r.source_object_id AND c.scope_key=r.scope_key
 WHERE r.round_id=rid AND s.agent=agentName AND s.enabled=1 AND r.scope_key=s.scope_key
   AND s.profile_ver=r.profile_ver AND s.schema_digest=r.schema_digest AND r.profile=s.profile
   AND r.state='Running' AND r.holder_id=worker AND c.holder_id=worker AND c.fencing_token=tokenNo AND r.fencing_token=tokenNo
   AND r.attempt_no=attempt AND r.snapshot_id=snap AND c.lease_until>UTC_TIMESTAMP(6) AND r.prev_id<=>c.scope_version_id FOR UPDATE;
 IF lockedId IS NULL OR total=0 OR validCount<>total THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.Fenced'; END IF;
END;

CREATE DEFINER='g1_def'@'%' PROCEDURE sp_nd_renew(IN rid BIGINT,IN worker VARCHAR(64),IN tokenNo BIGINT,IN attempt INT,IN snap VARCHAR(64))
SQL SECURITY DEFINER
BEGIN
 DECLARE EXIT HANDLER FOR SQLEXCEPTION BEGIN ROLLBACK; RESIGNAL; END;
 START TRANSACTION;
 CALL g1_guard(rid,worker,tokenNo,attempt,snap);
 UPDATE int_checkpoint c JOIN int_run r ON r.source_object_id=c.source_object_id AND c.scope_key=r.scope_key
 SET c.lease_until=UTC_TIMESTAMP(6)+INTERVAL 45 SECOND WHERE r.round_id=rid;
 COMMIT;
END;

CREATE DEFINER='g1_def'@'%' PROCEDURE sp_nd_fail(IN rid BIGINT,IN worker VARCHAR(64),IN tokenNo BIGINT,IN attempt INT,IN snap VARCHAR(64),IN reasonCode VARCHAR(64))
SQL SECURITY DEFINER
BEGIN
 DECLARE EXIT HANDLER FOR SQLEXCEPTION BEGIN ROLLBACK; RESIGNAL; END;
 START TRANSACTION;
 CALL g1_guard(rid,worker,tokenNo,attempt,snap);
 UPDATE ods_batch b JOIN int_run r ON r.id=b.run_id SET b.state='Isolated' WHERE r.round_id=rid AND b.attempt_no=attempt;
 UPDATE int_checkpoint c JOIN int_run r ON r.source_object_id=c.source_object_id AND c.scope_key=r.scope_key
 SET c.lease_until=NULL,c.holder_id=NULL,r.state='Failed',r.ended_at=UTC_TIMESTAMP(6),
     r.error_code=IF(reasonCode IN ('Schema','Snapshot','Batch','Publish','Interrupted','Source'),reasonCode,'Source') WHERE r.round_id=rid;
 COMMIT;
END;

CREATE DEFINER='g1_def'@'%' PROCEDURE sp_nd_stage(IN rid BIGINT,IN worker VARCHAR(64),IN tokenNo BIGINT,IN attempt INT,IN snap VARCHAR(64),
 IN runId BIGINT,IN seqNo INT,IN batchData JSON,IN digestValue CHAR(64))
SQL SECURITY DEFINER
BEGIN
 DECLARE bid BIGINT;
 DECLARE n INT;
 DECLARE cfg JSON;
 DECLARE company VARCHAR(64);
 DECLARE EXIT HANDLER FOR SQLEXCEPTION BEGIN ROLLBACK; RESIGNAL; END;
 START TRANSACTION;
 CALL g1_guard(rid,worker,tokenNo,attempt,snap);
 SELECT profile,scope_key INTO cfg,company FROM int_run WHERE round_id=rid AND id=runId;
 SET n=JSON_LENGTH(batchData);
 IF cfg IS NULL OR JSON_TYPE(batchData)<>'ARRAY' OR n IS NULL OR n NOT BETWEEN 1 AND 500 OR seqNo<1 OR n>cfg->>'$.page'
    OR OCTET_LENGTH(batchData)>8388608 OR digestValue IS NULL THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.Batch'; END IF;
 SET SESSION group_concat_max_len=1048576;
 SELECT MAX(id) INTO bid FROM ods_batch WHERE run_id=runId AND attempt_no=attempt AND batch_seq=seqNo;
 IF bid IS NOT NULL THEN
  IF NOT EXISTS(SELECT 1 FROM ods_batch WHERE id=bid AND row_count=n AND content_digest=digestValue)
    OR EXISTS(SELECT 1 FROM ods_stage WHERE batch_id=bid AND BINARY typed_payload<>BINARY JSON_UNQUOTE(JSON_EXTRACT(batchData,CONCAT('$[',row_no-1,']'))))
    THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.Conflict'; END IF;
 ELSE
  INSERT INTO ods_batch(run_id,attempt_no,batch_seq,row_count,content_digest,state,staged_at)
   VALUES(runId,attempt,seqNo,n,digestValue,'Staged',UTC_TIMESTAMP(6));
  SET bid=LAST_INSERT_ID();
  INSERT INTO ods_stage(batch_id,row_no,run_id,attempt_no,source_key,typed_payload,source_time,observed_at,digest)
  SELECT bid,j.pos,runId,attempt,CONCAT(cfg->>'$.keyType',':',JSON_UNQUOTE(JSON_EXTRACT(j.data,CONCAT('$.v.',cfg->>'$.pk')))),
    j.data,NULLIF(JSON_UNQUOTE(JSON_EXTRACT(j.data,CONCAT('$.v.',cfg->>'$.time'))),'null'),UTC_TIMESTAMP(6),SHA2(j.data,256)
  FROM JSON_TABLE(batchData,'$[*]' COLUMNS(pos FOR ORDINALITY,data LONGTEXT PATH '$' ERROR ON ERROR)) j
  WHERE JSON_SCHEMA_VALID(JSON_EXTRACT(cfg,'$.validation'),j.data)
    AND JSON_EXTRACT(j.data,'$.t')=JSON_EXTRACT(cfg,'$.types')
    AND (cfg->>'$.scope'='task' OR BINARY JSON_UNQUOTE(JSON_EXTRACT(j.data,CONCAT('$.v.',cfg->>'$.scope')))=BINARY company);
  IF ROW_COUNT()<>n OR NOT (digestValue<=>(SELECT SHA2(GROUP_CONCAT(digest ORDER BY row_no SEPARATOR ''),256) FROM ods_stage WHERE batch_id=bid))
   THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.Payload'; END IF;
 END IF;
 CALL g1_guard(rid,worker,tokenNo,attempt,snap);
 COMMIT;
 SELECT bid;
END;


CREATE DEFINER='g1_def'@'%' PROCEDURE sp_nd_publish(IN rid BIGINT,IN worker VARCHAR(64),IN tokenNo BIGINT,IN attempt INT,IN snap VARCHAR(64),IN manifest JSON)
SQL SECURITY DEFINER
BEGIN
 DECLARE requiredCount INT;
 DECLARE versionSet JSON;
 DECLARE EXIT HANDLER FOR SQLEXCEPTION BEGIN ROLLBACK; RESIGNAL; END;
 SET SESSION group_concat_max_len=1048576;
 SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
 START TRANSACTION;
 CALL g1_guard(rid,worker,tokenNo,attempt,snap);
 SELECT COUNT(*) INTO requiredCount FROM int_run WHERE round_id=rid;
 IF manifest IS NULL OR JSON_TYPE(manifest)<>'ARRAY' OR JSON_LENGTH(manifest)<>requiredCount OR
    requiredCount<>(SELECT COUNT(DISTINCT r.id)
      FROM int_run r JOIN JSON_TABLE(manifest,'$[*]' COLUMNS (
       runId BIGINT PATH '$.id', qty INT PATH '$.rows', batches INT PATH '$.batches',
       totalHash VARCHAR(64) PATH '$.digest', schemaHash VARCHAR(64) PATH '$.schema')) j ON r.id=j.runId
      LEFT JOIN (SELECT run_id,MIN(batch_seq) lo,MAX(batch_seq) hi,COUNT(*) num,SUM(row_count) qty,
                 SHA2(GROUP_CONCAT(content_digest ORDER BY batch_seq SEPARATOR ''),256) dig
        FROM ods_batch WHERE attempt_no=attempt AND state='Staged' GROUP BY run_id) b ON b.run_id=r.id
      WHERE r.round_id=rid AND r.schema_digest=j.schemaHash AND COALESCE(b.qty,0)=j.qty AND COALESCE(b.num,0)=j.batches
       AND IFNULL(b.lo,1)=1 AND COALESCE(b.hi,0)=j.batches AND COALESCE(b.dig,SHA2('',256))=j.totalHash)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.Manifest'; END IF;
 IF EXISTS(SELECT b.id FROM ods_batch b JOIN int_run r ON b.run_id=r.id
     LEFT JOIN ods_stage t ON t.batch_id=b.id AND t.attempt_no=b.attempt_no AND t.run_id=b.run_id
     WHERE r.round_id=rid AND b.attempt_no=attempt GROUP BY b.id,b.row_count,b.content_digest,b.state
     HAVING COUNT(t.row_no)<>b.row_count OR b.state<>'Staged' OR
       SHA2(GROUP_CONCAT(SHA2(t.typed_payload,256) ORDER BY t.row_no SEPARATOR ''),256)<>b.content_digest)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.Integrity'; END IF;
 -- The only indirectly scoped table in the reviewed Nanda profile must reference this attempt's authorized PTask.
 IF EXISTS(SELECT 1 FROM int_run r JOIN ods_stage t ON t.run_id=r.id AND t.attempt_no=attempt
    WHERE r.round_id=rid AND r.profile->>'$.scope'='task' AND NOT EXISTS(
      SELECT 1 FROM int_run p JOIN int_source_object s ON s.id=p.source_object_id JOIN ods_stage x ON x.run_id=p.id AND x.attempt_no=attempt
      WHERE p.round_id=rid AND s.object_name='PTask' AND JSON_EXTRACT(x.typed_payload,'$.v.id')=JSON_EXTRACT(t.typed_payload,'$.v.ptask_id')))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.TaskScope'; END IF;
 UPDATE int_run r JOIN int_checkpoint c ON c.source_object_id=r.source_object_id AND c.scope_key=r.scope_key
 LEFT JOIN int_run oldRun ON oldRun.id=c.scope_version_id AND oldRun.state='Published' AND oldRun.publish_seq=c.publish_seq
 JOIN JSON_TABLE(manifest,'$[*]' COLUMNS (runId BIGINT PATH '$.id',qty INT PATH '$.rows',totalHash VARCHAR(64) PATH '$.digest')) j ON j.runId=r.id
 SET r.publish_seq=c.publish_seq+1,r.base_id=IF(c.publish_seq=0,r.id,oldRun.base_id),r.row_count=j.qty,r.content_digest=j.totalHash
 WHERE r.round_id=rid AND (c.publish_seq=0 OR oldRun.base_id IS NOT NULL);
 IF ROW_COUNT()<>requiredCount THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.Previous'; END IF;
 INSERT INTO ods_observation(scope_version_id,row_no,source_object_id,scope_key,publish_seq,source_key,change_kind,typed_payload,source_time,observed_at,digest)
 SELECT r.id,ROW_NUMBER() OVER(PARTITION BY r.id ORDER BY t.source_key),r.source_object_id,r.scope_key,r.publish_seq,t.source_key,
    IF(h.id IS NULL,'Added','Changed'),t.typed_payload,t.source_time,t.observed_at,t.digest
 FROM int_run r JOIN ods_stage t ON t.run_id=r.id AND t.attempt_no=attempt
 LEFT JOIN v_nd_last h ON h.source_object_id=r.source_object_id AND h.scope_key=r.scope_key AND h.source_key=t.source_key
 WHERE r.round_id=rid AND (h.id IS NULL OR t.digest<>h.digest OR BINARY t.typed_payload<>BINARY h.typed_payload);
 INSERT INTO ods_observation(scope_version_id,row_no,source_object_id,scope_key,publish_seq,source_key,change_kind,observed_at)
 SELECT r.id,r.row_count+ROW_NUMBER() OVER(PARTITION BY r.id ORDER BY h.source_key),r.source_object_id,r.scope_key,r.publish_seq,h.source_key,
    'AbsentObserved',UTC_TIMESTAMP(6)
 FROM int_run r JOIN v_nd_last h ON h.source_object_id=r.source_object_id AND h.scope_key=r.scope_key
 LEFT JOIN ods_stage t ON t.run_id=r.id AND t.attempt_no=attempt AND t.source_key=h.source_key
 WHERE r.round_id=rid AND t.batch_id IS NULL;
 UPDATE ods_batch b JOIN int_run r ON r.id=b.run_id SET b.state='Published' WHERE r.round_id=rid AND b.attempt_no=attempt;
 SELECT JSON_OBJECTAGG(s.object_name,CAST(r.id AS CHAR)) INTO versionSet FROM int_run r JOIN int_source_object s ON s.id=r.source_object_id WHERE r.round_id=rid;
 INSERT INTO int_projection_work(projector_id,scope_version_id,projector_version,mapping_version,subject_key,inputs)
 SELECT s.projector_id,r.id,1,r.mapping_version,'FULL',versionSet FROM int_run r JOIN int_source_object s ON s.id=r.source_object_id WHERE r.id=rid;
 CALL g1_guard(rid,worker,tokenNo,attempt,snap);
 UPDATE int_run r JOIN int_checkpoint c ON c.source_object_id=r.source_object_id AND c.scope_key=r.scope_key
 LEFT JOIN (SELECT scope_version_id,SUM(change_kind='Added') a,SUM(change_kind='Changed') m,SUM(change_kind='AbsentObserved') d
   FROM ods_observation GROUP BY scope_version_id) t ON t.scope_version_id=r.id
 SET c.scope_version_id=r.id,c.publish_seq=r.publish_seq,c.holder_id=NULL,c.lease_until=NULL,
     r.added=COALESCE(t.a,0),r.changed=COALESCE(t.m,0),r.absent=COALESCE(t.d,0),
     r.state='Published',r.ended_at=UTC_TIMESTAMP(6),r.published_at=UTC_TIMESTAMP(6)
 WHERE r.round_id=rid AND c.lease_until>UTC_TIMESTAMP(6);
 IF ROW_COUNT()<>requiredCount*2 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.Fenced'; END IF;
 COMMIT;
 SELECT rid;
END;
