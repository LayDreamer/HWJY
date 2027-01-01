-- MySQL 8.4. A NULL slot releases historical rows. Duplicate live schedules abort this DDL.
ALTER TABLE int_nd_task
 ADD COLUMN data02_period INT GENERATED ALWAYS AS
 (IF(kind='periodic' AND state IN ('Queued','Running','Paused','Cancelling'),period_sec,NULL)) STORED,
 ADD UNIQUE INDEX uq_data02_period(org_id,alias_name,data02_period);
