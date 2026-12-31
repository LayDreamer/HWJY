-- Synthetic channel main only. No privileges on external ledgers.
CREATE TABLE mkt_m03_order (
 OrgId BIGINT NOT NULL, SubjectId BIGINT NOT NULL, OrderNo VARCHAR(32) NOT NULL,
 RequestKey CHAR(64) NOT NULL UNIQUE, Digest CHAR(64) NOT NULL, ActorId BIGINT NOT NULL,
 Qty INT NOT NULL, Kind VARCHAR(16) NOT NULL, Created DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
 PRIMARY KEY(OrgId,SubjectId,OrderNo), CHECK(Qty>0)
) ENGINE=InnoDB COLLATE=utf8mb4_0900_bin;

CREATE TABLE mkt_m03_trial_rule (
 OrgId BIGINT NOT NULL, SubjectId BIGINT NOT NULL, Product VARCHAR(32) NOT NULL,
 RuleVersion VARCHAR(40) NOT NULL, Points INT NOT NULL, Rebate INT NOT NULL, Used INT NOT NULL,
 Claimed BOOLEAN NOT NULL, PRIMARY KEY(OrgId,SubjectId,Product),
 CHECK(Points>=0 AND Rebate>=0 AND Used BETWEEN 0 AND Points AND (Claimed OR Used=0))
) ENGINE=InnoDB COLLATE=utf8mb4_0900_bin;

CREATE TABLE mkt_m03_line (
 OrgId BIGINT NOT NULL, SubjectId BIGINT NOT NULL, OrderNo VARCHAR(32) NOT NULL,
 LineId VARCHAR(32) NOT NULL, Doc VARCHAR(32) NOT NULL, RefOrder VARCHAR(32) NOT NULL,
 RefLine VARCHAR(32) NOT NULL, Warehouse VARCHAR(32) NOT NULL, Bin VARCHAR(32) NOT NULL, Basis JSON NULL,
 PRIMARY KEY(OrgId,SubjectId,OrderNo,LineId), UNIQUE KEY ux_line(OrgId,SubjectId,Doc),
 KEY ix_origin(OrgId,SubjectId,RefOrder,RefLine),
 FOREIGN KEY(OrgId,SubjectId,Doc) REFERENCES mkt_ch_event(OrgId,SubjectId,Doc)
) ENGINE=InnoDB COLLATE=utf8mb4_0900_bin;

CREATE TABLE mkt_m03_return_review (
 OrgId BIGINT NOT NULL, SubjectId BIGINT NOT NULL, Doc VARCHAR(32) NOT NULL, SaleDoc VARCHAR(32) NOT NULL,
 EventId VARCHAR(96) NOT NULL UNIQUE, RuleVersion VARCHAR(40) NOT NULL,
 Trial JSON NOT NULL, Recorded DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
 PRIMARY KEY(OrgId,SubjectId,Doc),KEY ix_sale(OrgId,SubjectId,SaleDoc),
 FOREIGN KEY(OrgId,SubjectId,Doc) REFERENCES mkt_m03_line(OrgId,SubjectId,Doc)
) ENGINE=InnoDB COLLATE=utf8mb4_0900_bin;