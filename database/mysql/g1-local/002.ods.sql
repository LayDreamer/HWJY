-- Support per-round governance history and reject anonymous scope keys.
ALTER TABLE int_projection_work
  ADD INDEX ix_g1_work_round (scope_version_id,mapping_version),
  ADD CONSTRAINT ck_g1_work_subject CHECK (CHAR_LENGTH(TRIM(subject_key)) > 0);
