-- Read-only. Each row must return 1. Executed only after local identity checks.
SELECT 'capture.identity',DATABASE()='hwjy_g1_capture' AND @@port=3306;
SELECT 'capture.tables',COUNT(*)=7 FROM information_schema.tables
 WHERE table_schema=database() AND engine='InnoDB' AND table_name IN
 ('int_source_object','int_run','int_checkpoint','ods_batch','ods_stage','ods_observation','int_projection_work');
SELECT 'capture.views',COUNT(*)=2 FROM information_schema.views
 WHERE table_schema=database() AND table_name IN ('v_nd_history','v_nd_last') AND security_type='DEFINER';
SELECT 'capture.routines',COUNT(*)=7 FROM information_schema.routines
 WHERE routine_schema=database() AND security_type='DEFINER' AND definer='g1_def@%';
SELECT 'capture.version',COUNT(*)=2 FROM p0_schema_migration WHERE Version IN ('20261227.101','20261227.105') AND Status='Succeeded';
SELECT 'capture.keys',COUNT(*)=5 FROM (
 SELECT table_name,index_name,GROUP_CONCAT(column_name ORDER BY seq_in_index) cols FROM information_schema.statistics
 WHERE table_schema=database() AND non_unique=0 GROUP BY table_name,index_name
) k WHERE (table_name,cols) IN (('int_run','source_object_id,scope_key,schedule_key'),
 ('ods_batch','run_id,attempt_no,batch_seq'),('ods_stage','run_id,attempt_no,source_key'),
 ('ods_observation','scope_version_id,source_key'),
 ('int_projection_work','projector_id,scope_version_id,projector_version,mapping_version,subject_key'));
SELECT 'capture.checkpoints',NOT EXISTS(
 SELECT 1 FROM int_checkpoint c LEFT JOIN int_run r ON r.id=c.scope_version_id
 WHERE c.publish_seq>0 AND (r.id IS NULL OR r.state<>'Published' OR c.publish_seq<>r.publish_seq
  OR c.source_object_id<>r.source_object_id OR c.scope_key<>r.scope_key OR EXISTS
  (SELECT 1 FROM int_run n WHERE n.source_object_id=c.source_object_id AND n.scope_key=c.scope_key
   AND n.state='Published' AND n.publish_seq>c.publish_seq)));
SELECT 'capture.batches',NOT EXISTS(
 SELECT 1 FROM int_run r LEFT JOIN (SELECT run_id,attempt_no,SUM(row_count) qty FROM ods_batch
 WHERE state='Published' GROUP BY run_id,attempt_no) b ON b.run_id=r.id AND r.attempt_no=b.attempt_no
 WHERE r.state='Published' AND r.row_count<>COALESCE(b.qty,0));
SELECT 'capture.history',NOT EXISTS(
 SELECT 1 FROM ods_observation h LEFT JOIN int_run r ON r.id=h.scope_version_id WHERE r.id IS NULL OR r.state<>'Published'
 OR h.publish_seq<>r.publish_seq OR h.source_object_id<>r.source_object_id
 OR (h.change_kind='AbsentObserved')<>(h.typed_payload IS NULL)
 OR NOT (SHA2(h.typed_payload,256)<=>h.digest));
SELECT 'capture.published-inputs',NOT EXISTS(
 SELECT 1 FROM int_run r JOIN int_source_object s ON s.id=r.source_object_id
 LEFT JOIN int_projection_work w ON w.scope_version_id=r.round_id AND w.projector_id=s.projector_id AND w.mapping_version=r.mapping_version
 WHERE r.state='Published' AND (w.id IS NULL OR w.subject_key<>'FULL'
 OR NOT (JSON_UNQUOTE(JSON_EXTRACT(w.inputs,CONCAT('$.',s.object_name)))<=>CAST(r.id AS CHAR))));
SELECT 'capture.rounds',NOT EXISTS(SELECT 1 FROM int_run WHERE state='Published' GROUP BY round_id
 HAVING COUNT(DISTINCT snapshot_id)<>1 OR COUNT(DISTINCT attempt_no)<>1 OR COUNT(DISTINCT publish_seq)<>1);
SELECT 'capture.drained',NOT EXISTS(SELECT 1 FROM int_projection_work WHERE state IN ('Pending','Running') OR confirmed_at IS NULL);
