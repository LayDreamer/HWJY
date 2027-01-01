-- Mirror the scope invariant on the completion side of the out-of-database acknowledgment.
ALTER TABLE std_projection_applied
  ADD INDEX ix_g1_applied_round (scope_version_id,mapping_version),
  ADD CONSTRAINT ck_g1_applied_subject CHECK (CHAR_LENGTH(TRIM(subject_key)) > 0);
