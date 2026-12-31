-- Standalone synthetic ODS only. One authorized stream per schema.
CREATE TABLE ods_control (
 slot int PRIMARY KEY, boundary char(64) NOT NULL, config char(64) NOT NULL,
 valid_until datetime(6) NOT NULL, permit boolean NOT NULL, stopped boolean NOT NULL DEFAULT 0,
 published bigint NOT NULL DEFAULT 0
);
CREATE TABLE ods_run (
 run_id bigint PRIMARY KEY, prior_id bigint NOT NULL, config char(64) NOT NULL, stream_hash char(64) NOT NULL,
 started datetime(6) NOT NULL, deadline datetime(6) NOT NULL, epoch int NOT NULL,
 expires datetime(6) NOT NULL, state varchar(18) NOT NULL, error_code varchar(64),
 parts int NOT NULL, total int, digest char(64), finished datetime(6)
);
CREATE TABLE ods_part (
 run_id bigint, part int, obj varchar(64) COLLATE utf8mb4_bin NOT NULL,
 lo bigint, hi bigint, n int NOT NULL, pages int NOT NULL, digest char(64) NOT NULL, epoch int NOT NULL,
 PRIMARY KEY(run_id,part)
);
CREATE TABLE ods_page (
 run_id bigint, part int, seq int, cursor_id bigint, n int, bytes int, digest char(64), epoch int,
 PRIMARY KEY(run_id,part,seq)
);
CREATE TABLE ods_item (
 run_id bigint, obj varchar(64) COLLATE utf8mb4_bin, pk bigint, part int, seq int,
 body longblob NOT NULL, h binary(32) GENERATED ALWAYS AS (unhex(sha2(body,256))) STORED,
 PRIMARY KEY(run_id,obj,pk), KEY pages(run_id,part,seq,pk)
);
CREATE VIEW ods_visible AS SELECT i.* FROM ods_item i JOIN ods_control c ON c.published=i.run_id
 JOIN ods_run r ON r.run_id=i.run_id WHERE c.slot=1 AND r.state='Published';
CREATE VIEW ods_changes AS
 SELECT i.run_id,i.obj,i.pk,IF(b.pk IS NULL,'New','Changed') kind,hex(b.h) old_hash,hex(i.h) new_hash
 FROM ods_run r JOIN ods_item i ON i.run_id=r.run_id
 LEFT JOIN ods_item b ON b.run_id=r.prior_id AND b.obj=i.obj AND b.pk=i.pk
 WHERE r.state='Published' AND (b.pk IS NULL OR b.h<>i.h)
 UNION ALL
 SELECT r.run_id,b.obj,b.pk,'MissingReview',hex(b.h),NULL
 FROM ods_run r JOIN ods_item b ON b.run_id=r.prior_id
 LEFT JOIN ods_item i ON i.run_id=r.run_id AND i.obj=b.obj AND i.pk=b.pk
 WHERE r.state='Published' AND i.pk IS NULL;
CREATE VIEW ods_status AS
 SELECT r.run_id,r.prior_id,r.state,r.epoch-1 AS retries,r.error_code,
   TIMESTAMPDIFF(MICROSECOND,r.started,coalesce(r.finished,utc_timestamp(6))) DIV 1000 AS elapsed_ms,
   r.parts,(SELECT COUNT(*) FROM ods_part x WHERE x.run_id=r.run_id) AS completed_parts,
   (SELECT COUNT(*) FROM ods_page p WHERE p.run_id=r.run_id) AS completed_pages,
   (SELECT IFNULL(SUM(n),0) FROM ods_page p WHERE p.run_id=r.run_id) AS staged,
   r.total,r.digest,r.expires,r.deadline,c.published=r.run_id AS active
 FROM ods_run r JOIN ods_control c ON c.slot=1;
