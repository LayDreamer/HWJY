-- Read-only. Platform tables keep their own release history.
SELECT 'main.identity',DATABASE()='hwjy_g1_main' AND @@port=3306;
SELECT 'main.tables',COUNT(*)=6 FROM information_schema.tables WHERE table_schema=database() AND engine='InnoDB'
 AND table_name IN ('pub_worker_lease','mdm_product','mdm_product_mapping','mdm_mapping_revision','dq_issue','std_projection_applied');
SELECT 'main.version',COUNT(*)=2 FROM p0_schema_migration WHERE Version IN ('20261227.102','20261227.106') AND Status='Succeeded';
SELECT 'main.keys',COUNT(*)=5 FROM (
 SELECT table_name,index_name,GROUP_CONCAT(column_name ORDER BY seq_in_index) cols FROM information_schema.statistics
 WHERE table_schema=database() AND non_unique=0 GROUP BY table_name,index_name
) k WHERE (table_name,cols) IN (('mdm_product_mapping','source_object_id,source_key,open_slot'),
 ('mdm_product_mapping','source_object_id,source_key,mapping_version'),
 ('mdm_mapping_revision','subject_id,org_id,actor,request_key'),('dq_issue','issue_key'),
 ('std_projection_applied','projector_id,scope_version_id,projector_version,mapping_version,subject_key'));
SELECT 'main.intervals',NOT EXISTS(SELECT 1 FROM mdm_product_mapping x JOIN mdm_product_mapping y
 ON x.source_object_id=y.source_object_id AND x.source_key=y.source_key AND x.id<y.id
 AND (x.valid_to IS NULL OR y.valid_from<x.valid_to) AND (y.valid_to IS NULL OR x.valid_from<y.valid_to));
SELECT 'main.references',NOT EXISTS(SELECT 1 FROM mdm_product_mapping m
 LEFT JOIN mdm_mapping_revision v ON m.mapping_version=v.id LEFT JOIN mdm_product p ON p.id=m.product_id
 WHERE v.id IS NULL OR p.id IS NULL OR p.status<>'LocalTest' OR v.product_id<>m.product_id OR m.valid_from<>v.effective_at);
SELECT 'main.issues',NOT EXISTS(SELECT 1 FROM dq_issue WHERE observation_id IS NULL OR detected_scope_version_id IS NULL
 OR (state='Reviewed' AND (reviewer_id IS NULL OR handled_by IS NULL OR handled_by=reviewer_id)));
SELECT 'main.applied',NOT EXISTS(SELECT 1 FROM std_projection_applied WHERE subject_key<>'FULL'
 OR JSON_LENGTH(inputs)=0 OR (visible=1 AND result_ref IN ('Superseded','Quarantined')));
SELECT 'main.api',COUNT(*)=12 FROM base_api a JOIN base_permission_api p ON p.ApiId=a.Id
 JOIN base_permission m ON m.Id=p.PermissionId AND m.Enabled=1 AND m.IsDeleted=0
 WHERE a.Path LIKE '/api/admin/nanda/%' AND a.Enabled=1 AND a.IsDeleted=0 AND a.EnabledParams=0 AND a.EnabledResult=0;
