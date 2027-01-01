CREATE TABLE int_nd_guard(round_id BIGINT PRIMARY KEY,connection_id BIGINT NOT NULL);
DROP PROCEDURE sp_nd_publish;
CREATE DEFINER='g1_def'@'%' PROCEDURE sp_nd_publish(IN rid BIGINT,IN worker VARCHAR(64),IN tokenNo BIGINT,IN attempt INT,IN snap VARCHAR(64),IN manifest JSON)
SQL SECURITY DEFINER
BEGIN
 DECLARE requiredCount INT;
 DECLARE versionSet JSON;
 DECLARE ownerConnection BIGINT;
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
        FROM ods_batch WHERE run_id IN (SELECT id FROM int_run WHERE round_id=rid) AND attempt_no=attempt AND state='Staged' GROUP BY run_id) b ON b.run_id=r.id
      WHERE r.round_id=rid AND r.schema_digest=j.schemaHash AND j.qty BETWEEN 0 AND COALESCE(r.profile->>'$.rowLimit',10000)
       AND j.batches=CEIL(j.qty/(r.profile->>'$.page')) AND j.batches<=16384 AND COALESCE(b.qty,0)=j.qty AND COALESCE(b.num,0)=j.batches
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
 SELECT connection_id INTO ownerConnection FROM int_nd_guard WHERE round_id=rid FOR UPDATE;
 IF ownerConnection IS NOT NULL AND NOT (IS_USED_LOCK(CONCAT('r1-',rid))<=>ownerConnection)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.ParentFenced'; END IF;
 UPDATE int_run r JOIN int_checkpoint c ON c.source_object_id=r.source_object_id AND c.scope_key=r.scope_key
 LEFT JOIN int_run oldRun ON oldRun.id=c.scope_version_id AND oldRun.state='Published' AND oldRun.publish_seq=c.publish_seq
 JOIN JSON_TABLE(manifest,'$[*]' COLUMNS (runId BIGINT PATH '$.id',qty INT PATH '$.rows',totalHash VARCHAR(64) PATH '$.digest')) j ON j.runId=r.id
 SET r.publish_seq=c.publish_seq+1,r.base_id=IF(c.publish_seq=0 OR oldRun.schema_digest<>r.schema_digest OR r.schedule_key LIKE 'baseline-%',r.id,oldRun.base_id),r.row_count=j.qty,r.content_digest=j.totalHash
 WHERE r.round_id=rid AND (c.publish_seq=0 OR oldRun.base_id IS NOT NULL);
 IF ROW_COUNT()<>requiredCount THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.Previous'; END IF;
 INSERT INTO ods_observation(scope_version_id,row_no,source_object_id,scope_key,publish_seq,source_key,change_kind,typed_payload,source_time,observed_at,digest)
 SELECT r.id,ROW_NUMBER() OVER(PARTITION BY r.id ORDER BY t.source_key),r.source_object_id,r.scope_key,r.publish_seq,t.source_key,
    IF(h.id IS NULL,'Added','Changed'),t.typed_payload,t.source_time,t.observed_at,t.digest
 FROM int_run r JOIN ods_stage t ON t.run_id=r.id AND t.attempt_no=attempt
 LEFT JOIN (SELECT source_object_id,scope_key,source_key,id,typed_payload,digest FROM (
    SELECT o.source_object_id,o.scope_key,o.source_key,o.id,o.typed_payload,o.digest,o.change_kind,
     ROW_NUMBER() OVER(PARTITION BY o.source_object_id,o.scope_key,o.source_key ORDER BY o.publish_seq DESC) pos
    FROM v_nd_history o JOIN int_run target ON target.source_object_id=o.source_object_id AND target.scope_key=o.scope_key
     AND target.round_id=rid) ranked WHERE pos=1 AND change_kind<>'AbsentObserved') h ON h.source_object_id=r.source_object_id AND h.scope_key=r.scope_key AND h.source_key=t.source_key
 WHERE r.round_id=rid AND (r.base_id=r.id OR h.id IS NULL OR t.digest<>h.digest OR BINARY t.typed_payload<>BINARY h.typed_payload);
 INSERT INTO ods_observation(scope_version_id,row_no,source_object_id,scope_key,publish_seq,source_key,change_kind,observed_at)
 SELECT r.id,r.row_count+ROW_NUMBER() OVER(PARTITION BY r.id ORDER BY h.source_key),r.source_object_id,r.scope_key,r.publish_seq,h.source_key,
    'AbsentObserved',UTC_TIMESTAMP(6)
 FROM int_run r JOIN (SELECT source_object_id,scope_key,source_key,id,typed_payload,digest FROM (
    SELECT o.source_object_id,o.scope_key,o.source_key,o.id,o.typed_payload,o.digest,o.change_kind,
     ROW_NUMBER() OVER(PARTITION BY o.source_object_id,o.scope_key,o.source_key ORDER BY o.publish_seq DESC) pos
    FROM v_nd_history o JOIN int_run target ON target.source_object_id=o.source_object_id AND target.scope_key=o.scope_key
     AND target.round_id=rid) ranked WHERE pos=1 AND change_kind<>'AbsentObserved') h ON h.source_object_id=r.source_object_id AND h.scope_key=r.scope_key
 LEFT JOIN ods_stage t ON t.run_id=r.id AND t.attempt_no=attempt AND t.source_key=h.source_key
 WHERE r.round_id=rid AND t.batch_id IS NULL;
 UPDATE ods_batch b JOIN int_run r ON r.id=b.run_id SET b.state='Published' WHERE r.round_id=rid AND b.attempt_no=attempt;
 SELECT JSON_OBJECTAGG(s.object_name,CAST(r.id AS CHAR)) INTO versionSet FROM int_run r JOIN int_source_object s ON s.id=r.source_object_id WHERE r.round_id=rid;
 INSERT INTO int_projection_work(projector_id,scope_version_id,projector_version,mapping_version,subject_key,inputs)
 SELECT s.projector_id,r.id,1,r.mapping_version,'FULL',versionSet FROM int_run r JOIN int_source_object s ON s.id=r.source_object_id WHERE r.id=rid;
 CALL g1_guard(rid,worker,tokenNo,attempt,snap);
 SELECT connection_id INTO ownerConnection FROM int_nd_guard WHERE round_id=rid FOR UPDATE;
 IF ownerConnection IS NOT NULL AND NOT (IS_USED_LOCK(CONCAT('r1-',rid))<=>ownerConnection)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.ParentFenced'; END IF;
 UPDATE int_run r JOIN int_checkpoint c ON c.source_object_id=r.source_object_id AND c.scope_key=r.scope_key
 LEFT JOIN (SELECT scope_version_id,SUM(change_kind='Added') a,SUM(change_kind='Changed') m,SUM(change_kind='AbsentObserved') d
   FROM ods_observation WHERE scope_version_id IN (SELECT id FROM int_run WHERE round_id=rid) GROUP BY scope_version_id) t ON t.scope_version_id=r.id
 SET c.scope_version_id=r.id,c.publish_seq=r.publish_seq,c.holder_id=NULL,c.lease_until=NULL,
     r.added=COALESCE(t.a,0),r.changed=COALESCE(t.m,0),r.absent=COALESCE(t.d,0),
     r.state='Published',r.ended_at=UTC_TIMESTAMP(6),r.published_at=UTC_TIMESTAMP(6)
 WHERE r.round_id=rid AND c.lease_until>UTC_TIMESTAMP(6);
 IF ROW_COUNT()<>requiredCount*2 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.Fenced'; END IF;
 COMMIT;
 SELECT rid;
END;
