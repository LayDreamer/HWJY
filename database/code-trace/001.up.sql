-- Only the isolated candidate main database. Run with the application offline.
-- Keep version/hash in the candidate migration journal. A pre-existing name is a conflict.
CREATE TABLE mkt_ct_case (
 id BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
 subject_id VARCHAR(64) NOT NULL, org_id VARCHAR(64) NOT NULL,
 business_key CHAR(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
 code_id VARCHAR(128) NOT NULL, physical_item_id VARCHAR(128) NOT NULL, source_instance VARCHAR(96) NOT NULL,
 original_status VARCHAR(48) NOT NULL, reason VARCHAR(256) NOT NULL, occurred_at DATETIME(6) NOT NULL,
 version_no BIGINT NOT NULL, state VARCHAR(32) NOT NULL, updated_at DATETIME(6) NOT NULL,
 adopted BOOL NOT NULL DEFAULT 0, held BOOL NOT NULL DEFAULT 1,
 UNIQUE KEY uk_ct_scope_item(subject_id,org_id,business_key),
 INDEX ix_ct_queue(subject_id,org_id,state,updated_at,id),
 INDEX ix_ct_recent(subject_id,org_id,updated_at,id),
 INDEX ix_ct_code(subject_id,org_id,code_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_bin;

-- No UPDATE / DELETE grants for the application on this append-only ledger.
CREATE TABLE mkt_ct_event (
 case_id BIGINT NOT NULL, version_no BIGINT NOT NULL, actor_id BIGINT NOT NULL,
 action VARCHAR(24) NOT NULL, receipt_id CHAR(36) NOT NULL, at_utc DATETIME(6) NOT NULL,
 evidence_ref VARCHAR(128) NOT NULL, decision VARCHAR(24) NOT NULL, conclusion VARCHAR(24) NOT NULL,
 state VARCHAR(32) NOT NULL, appeal_id VARCHAR(64) NOT NULL, mapping_version VARCHAR(96) NOT NULL,
 product_id VARCHAR(128) NOT NULL, relation_version VARCHAR(96) NOT NULL,
 mapping_status VARCHAR(24) NOT NULL, recheck_status VARCHAR(24) NOT NULL, correction_status VARCHAR(24) NOT NULL,
 evidence_key VARCHAR(128) GENERATED ALWAYS AS
    (CASE WHEN action IN ('supplement','appeal') THEN evidence_ref ELSE NULL END) STORED,
 PRIMARY KEY (case_id,version_no), UNIQUE KEY uk_ct_receipt(receipt_id),
 UNIQUE KEY uk_ct_evidence(case_id,evidence_key),
 INDEX ix_ct_review(case_id,appeal_id,actor_id,action),
 CONSTRAINT fk_ct_event FOREIGN KEY(case_id) REFERENCES mkt_ct_case(id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_bin;

-- An in-progress key and the completed receipt are part of a single transaction.
CREATE TABLE mkt_ct_receipt (
 actor_id BIGINT NOT NULL, request_key CHAR(36) NOT NULL,
 subject_id VARCHAR(64) NOT NULL, org_id VARCHAR(64) NOT NULL, action VARCHAR(24) NOT NULL,
 digest CHAR(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
 case_id BIGINT NULL, version_no BIGINT NULL, created_at DATETIME(6) NOT NULL,
 PRIMARY KEY(actor_id,request_key),
 CONSTRAINT fk_ct_receipt FOREIGN KEY(case_id,version_no) REFERENCES mkt_ct_event(case_id,version_no)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_bin;
