CREATE TABLE g2_test_order (
 id VARCHAR(96) PRIMARY KEY, qty INT NOT NULL, state VARCHAR(24) NOT NULL, session_id BIGINT NOT NULL
) ENGINE=InnoDB;
CREATE TABLE g2_test_ledger (
 event_id VARCHAR(96), kind VARCHAR(80), qty INT NOT NULL, session_id BIGINT NOT NULL,
 PRIMARY KEY(event_id,kind)
) ENGINE=InnoDB;
CREATE TABLE g2_test_observed (
 delivery BIGINT PRIMARY KEY, session_id BIGINT NOT NULL
) ENGINE=InnoDB;
CREATE TABLE g2_test_remote (
 request_id VARCHAR(64) PRIMARY KEY, event_id VARCHAR(96) UNIQUE, submits INT, queries INT, result VARCHAR(32)
) ENGINE=InnoDB;
CREATE TABLE g2_test_sync (k VARCHAR(128) PRIMARY KEY, n INT NOT NULL) ENGINE=InnoDB;
CREATE TABLE g2_test_transition (
 event_id VARCHAR(96), consumer_key VARCHAR(80), state VARCHAR(24), external_state VARCHAR(24),
 attempt INT, delay_us BIGINT, renewal BOOLEAN, changed DATETIME(6), INDEX (event_id, state)
) ENGINE=InnoDB;
