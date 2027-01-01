-- COLLECT02-001. Dedicated segmented stream only. Requires G1 ODS and the READY-03 candidate tables.
CREATE TABLE int_c02_release (
 batch bigint PRIMARY KEY, org bigint NOT NULL, company int NOT NULL, instance varchar(64) NOT NULL,
 revision int NOT NULL, task varchar(96) NOT NULL, digest char(64) NOT NULL, total int NOT NULL,
 published_at datetime(6) NOT NULL, UNIQUE(instance,task)
);
CREATE VIEW ods_c02_rows AS
 SELECT i.run_id,i.obj,i.pk,i.body,i.h FROM ods_item i JOIN int_c02_release b ON b.batch=i.run_id;
CREATE TABLE ods_c02_file (
 source varchar(12), instance varchar(64), company int, org varchar(40), batch bigint,
 config char(64) NOT NULL, total int NOT NULL, digest char(64), published_at datetime(6),
 PRIMARY KEY(source,instance,company,org,batch)
);
CREATE TABLE ods_c02_raw (
 source varchar(12), instance varchar(64), company int, org varchar(40), batch bigint,
 seq int, obj varchar(64) NOT NULL, locator char(64) NOT NULL, body longblob NOT NULL, reason varchar(512),
 PRIMARY KEY(source,instance,company,org,batch,seq), UNIQUE(source,instance,company,org,batch,locator)
);
CREATE VIEW ods_c02_offline AS SELECT i.* FROM ods_c02_raw i JOIN ods_c02_file f
 USING(source,instance,company,org,batch) WHERE f.published_at IS NOT NULL;
-- Execute as one command from CREATE TRIGGER through END.
CREATE TRIGGER c02_publish BEFORE UPDATE ON ods_control FOR EACH ROW
BEGIN
 DECLARE rid BIGINT;
 DECLARE ok INT DEFAULT 0;
 IF NEW.published<>OLD.published THEN
  SET rid=NEW.published;
  CALL g1_guard(rid,@c_worker,@c_token,@c_attempt,@c_snapshot);
  SELECT 1 INTO ok FROM int_run r JOIN int_source_object s ON s.id=r.source_object_id
   JOIN int_nd_floor f ON f.instance_name=s.source_instance_id
   JOIN int_nd_permit p ON p.round_id=r.id AND p.attempt_no=r.attempt_no
   JOIN int_nd_guard g ON g.round_id=r.id JOIN ods_run j ON j.run_id=r.id
   WHERE r.id=rid AND p.claim_token=r.fencing_token AND p.connection_id=g.connection_id
    AND p.org_id=f.org_id AND p.instance_name=f.instance_name AND p.company_id=f.company_id
    AND f.alias_name=s.projector_id AND r.scope_key=CAST(f.company_id AS CHAR)
    AND p.revision=f.revision AND p.profile_ref=r.profile->>'$.ref' AND p.task_key=r.schedule_key
    AND p.task_fence>0 AND p.worker_epoch>0 AND IS_USED_LOCK(CONCAT('r1-',rid))=g.connection_id
    AND j.config=NEW.config AND j.config=p.profile_ref AND j.state='Published'
    AND j.prior_id=OLD.published AND j.expires>UTC_TIMESTAMP(6) AND j.deadline>UTC_TIMESTAMP(6)
    AND NEW.permit=1 AND NEW.stopped=0 AND NEW.valid_until>UTC_TIMESTAMP(6)
    AND j.total=(SELECT SUM(n) FROM ods_part WHERE run_id=rid)
    AND 40=(SELECT COUNT(DISTINCT obj) FROM ods_part WHERE run_id=rid)
   FOR SHARE;
  IF ok<>1 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.Retired'; END IF;
  INSERT INTO int_c02_release
   SELECT rid,p.org_id,p.company_id,p.instance_name,p.revision,p.task_key,j.digest,j.total,UTC_TIMESTAMP(6)
   FROM int_nd_permit p JOIN ods_run j ON j.run_id=p.round_id WHERE p.round_id=rid AND p.attempt_no=@c_attempt;
  UPDATE int_run r JOIN int_source_object s ON s.id=r.source_object_id
   JOIN int_checkpoint c ON c.source_object_id=s.id AND c.scope_key=r.scope_key
   JOIN (SELECT obj,SUM(n) n FROM ods_part WHERE run_id=rid GROUP BY obj) x ON x.obj=s.object_name
   SET r.state='Published',r.published_at=UTC_TIMESTAMP(6),r.ended_at=UTC_TIMESTAMP(6),r.row_count=x.n,
   r.consistency='Segmented-RR',r.publish_seq=c.publish_seq+1,c.publish_seq=c.publish_seq+1,
   c.scope_version_id=r.id,c.holder_id=NULL,c.lease_until=NULL
   WHERE r.round_id=rid AND c.lease_until>UTC_TIMESTAMP(6);
  IF ROW_COUNT()<>80 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='G1.Incomplete'; END IF;
 END IF;
END;
