-- One logical object edition can reference an earlier immutable physical projection.
CREATE TABLE std_nd_slice(
 org_id BIGINT NOT NULL,scope_version_id BIGINT NOT NULL,object_id BIGINT NOT NULL,
 material_round BIGINT NOT NULL,input_id BIGINT NOT NULL,row_count INT NOT NULL,
 proof CHAR(64) CHARACTER SET ascii COLLATE ascii_bin,
 PRIMARY KEY(org_id,scope_version_id,object_id),
 INDEX ix_nd_reuse(org_id,object_id,proof,row_count,material_round)
);
INSERT INTO std_nd_slice(org_id,scope_version_id,object_id,material_round,input_id,row_count)
 SELECT org_id,scope_version_id,object_id,scope_version_id,MIN(input_id),COUNT(*)
 FROM std_nd_fact GROUP BY org_id,scope_version_id,object_id;
CREATE SQL SECURITY INVOKER VIEW v_nd_fact AS
 SELECT s.org_id,s.scope_version_id,s.object_id,f.row_id,f.observation_id,s.input_id,
 IF(s.material_round=s.scope_version_id OR f.change_kind IN ('Cancelled','DeletedFlag'),f.change_kind,'Unchanged') AS change_kind,
 f.fields_json,f.review_note,f.observed_at
 FROM std_nd_slice s JOIN std_nd_fact f ON f.org_id=s.org_id AND f.object_id=s.object_id AND f.scope_version_id=s.material_round;
