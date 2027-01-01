-- Only before first staging. Deliberately fails on retained data.
CREATE TEMPORARY TABLE c02_empty(n int CHECK(n=0));
INSERT INTO c02_empty SELECT COUNT(*) FROM int_c02_release;
INSERT INTO c02_empty SELECT COUNT(*) FROM ods_c02_file;
INSERT INTO c02_empty SELECT COUNT(*) FROM ods_run;
DROP TEMPORARY TABLE c02_empty;
DROP TRIGGER c02_publish;
DROP VIEW ods_c02_rows,ods_c02_offline;
DROP TABLE int_c02_release,ods_c02_raw,ods_c02_file;
