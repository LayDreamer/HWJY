CREATE TEMPORARY TABLE c02_empty(n int CHECK(n=0));
INSERT INTO c02_empty SELECT COUNT(*) FROM std_c02_batch;
INSERT INTO c02_empty SELECT COUNT(*) FROM int_c02_access;
DROP TEMPORARY TABLE c02_empty;
DROP TABLE std_c02_receipt,std_c02_cursor,std_c02_line,std_c02_batch,int_c02_access;
