-- Match the whole backup pair after first use. Never discard a shared edition.
CREATE TEMPORARY TABLE r1_slice_guard(n INT CHECK(n=0));
INSERT INTO r1_slice_guard SELECT COUNT(*) FROM std_nd_slice WHERE proof IS NOT NULL;
DROP TEMPORARY TABLE r1_slice_guard;
DROP VIEW v_nd_fact;
DROP TABLE std_nd_slice;
