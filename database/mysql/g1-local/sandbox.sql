CREATE DATABASE hwjy_nd_sandbox CHARACTER SET utf8mb4 COLLATE utf8mb4_bin;
USE hwjy_nd_sandbox;
CREATE TABLE `Company` (
  `id` int(11) NOT NULL,
  `code` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `sname` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `active` int(11) NULL,
  `delete` int(11) NOT NULL,
  PRIMARY KEY(id)
) ENGINE=InnoDB;
INSERT INTO `Company` VALUES
(7307,'LAB-A1','LAB-1',1,0),
(9000,'LAB-A1','LAB-9000',1,0);
CREATE TABLE `Product` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `catgory_id` int(11) NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pcode` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `time` datetime NULL,
  `spec` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pack_level` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pack_rate` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pure` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `delete` int(11) NOT NULL,
  `is_checked` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Product` VALUES
(1,7307,1,'同名样品','001.','2026-12-01 10:00:00','','box','4','LAB-1',0,1),
(2,7307,2,'同名样品','002a ','2026-12-01 10:00:00',NULL,'box','5','LAB-2',0,1),
(3,7307,0,'同名样品','003a ','2026-12-01 10:00:00',NULL,'box','6','LAB-3',0,1),
(4,7307,99,'同名样品','004a ','2026-12-01 10:00:00',NULL,'box','7','LAB-4',0,1),
(5,7307,NULL,'同名样品','005a ','2026-12-01 10:00:00',NULL,'box','8','LAB-5',0,1),
(6,7307,-1,'同名样品','006a ','2026-12-01 10:00:00',NULL,'box','9','LAB-6',0,1),
(9000,7408,1,'同名样品','009000a ','2026-12-01 10:00:00',NULL,'box','9003','LAB-9000',0,1);
CREATE TABLE `Distributer` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `company_p_id` int(11) NULL,
  `company_b_id` int(11) NULL,
  `dcatgory_id` int(11) NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `status` int(11) NULL,
  `area` varchar(2000) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `delete` int(11) NOT NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Distributer` VALUES
(1,7307,7307,7501,1,'LAB-1',1,'LAB-1',0),
(2,7307,7501,7502,2,'LAB-2',1,'LAB-2',1),
(9000,7408,7501,16500,9000,'LAB-9000',1,'LAB-9000',0);
CREATE TABLE `Catgory` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `parent_id` int(11) NULL,
  `name` varchar(45) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Catgory` VALUES
(1,7307,0,'LAB-1'),
(2,7307,2,'LAB-2'),
(9000,7408,1,'LAB-9000');
CREATE TABLE `DCatgory` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `parent_id` int(11) NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `DCatgory` VALUES
(1,7307,0,'LAB-1'),
(2,7307,1,'LAB-2'),
(9000,7408,1,'LAB-9000');
CREATE TABLE `ApplyCode` (
  `id` int(11) NOT NULL,
  `companyID` int(11) NULL,
  `orderNo` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `amount` int(11) NULL,
  `status` int(11) NULL,
  `createTime` datetime NULL,
  `parentID` int(11) NULL,
  `ruleID` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`companyID`,id)
) ENGINE=InnoDB;
INSERT INTO `ApplyCode` VALUES
(1,7307,'LAB-1',1,1,'2026-12-01 10:00:00',1,1),
(2,7307,'LAB-2',1,1,'2026-12-01 10:00:00',1,2),
(9000,7408,'LAB-9000',1,1,'2026-12-01 10:00:00',1,9000);
CREATE TABLE `ApplyCodeCfgRule` (
  `id` int(11) NOT NULL,
  `companyID` int(11) NULL,
  `type` int(11) NULL,
  `length` int(11) NULL,
  `status` int(11) NULL,
  `createTime` datetime NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`companyID`,id)
) ENGINE=InnoDB;
INSERT INTO `ApplyCodeCfgRule` VALUES
(1,7307,1,1,1,'2026-12-01 10:00:00'),
(2,7307,1,1,1,'2026-12-01 10:00:00'),
(9000,7408,1,1,1,'2026-12-01 10:00:00');
CREATE TABLE `GenCodeResult` (
  `id` int(11) NOT NULL,
  `companyID` int(11) NULL,
  `orderID` int(11) NULL,
  `cfgID` int(11) NULL,
  `codelen` int(11) NULL,
  `idx` int(11) NULL,
  `createTime` datetime NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`companyID`,id)
) ENGINE=InnoDB;
INSERT INTO `GenCodeResult` VALUES
(1,7307,1,1,1,1,'2026-12-01 10:00:00'),
(2,7307,2,2,1,1,'2026-12-01 10:00:00'),
(9000,7408,9000,9000,1,1,'2026-12-01 10:00:00');
CREATE TABLE `PTask` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `product_id` int(11) NULL,
  `ptorder` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pack_time` datetime NULL,
  `batchno` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pack_level` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pack_rate` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `count` int(11) NULL,
  `status` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `line_id` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `PTask` VALUES
(1,7307,1,'LAB-1','2026-12-01 10:00:00','B1','box','4',4,'finish',1),
(2,7307,2,'LAB-2','2026-12-01 10:00:00','B2','box','4',4,'finish',2),
(9000,7408,9000,'LAB-9000','2026-12-01 10:00:00','B9000','box','4',4,'finish',9000);
CREATE TABLE `CodeRelation` (
  `id` int(11) NOT NULL,
  `ptask_id` int(11) NULL,
  `parent_id` int(11) NULL,
  `code` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `acode` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `bcode` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `unpack` int(11) NULL,
  `count` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`ptask_id`,id)
) ENGINE=InnoDB;
INSERT INTO `CodeRelation` VALUES
(1,1,0,'LAB-X1','LAB-A0','LAB-X1',0,4),
(2,1,1,'LAB-U2','LAB-A1','LAB-U2',0,4),
(3,1,1,'LAB-U3','LAB-A2','LAB-U3',0,4),
(4,1,2,'LAB-U4','LAB-A3','LAB-U4',0,4),
(5,2,0,'LAB-X2','LAB-A4','LAB-X2',0,4),
(6,2,5,'LAB-U6','LAB-A5','LAB-U6',0,4),
(7,2,5,'LAB-U2','LAB-A6','LAB-U2',1,4),
(8,1,99,'LAB-U8','LAB-A7','LAB-U8',0,4),
(9,1,10,'LAB-U9','LAB-A8','LAB-U9',0,4),
(10,1,9,'LAB-U10','LAB-A9','LAB-U10',0,4),
(11,1,1,'LAB-U11','LAB-A10','LAB-U11',0,4),
(9000,9000,0,'LAB-U9000','LAB-A8999','LAB-U9000',0,4);
CREATE TABLE `Line` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `line_id` int(11) NULL,
  `status` int(11) NULL,
  `bind_time` datetime NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Line` VALUES
(1,7307,1,1,'2026-12-01 10:00:00'),
(2,7307,2,1,'2026-12-01 10:00:00'),
(9000,7408,9000,1,'2026-12-01 10:00:00');
CREATE TABLE `Sheet` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `sorder` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `type` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `subtype` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `from_id` int(11) NULL,
  `to_id` int(11) NULL,
  `count` int(11) NULL,
  `ptask_id` int(11) NULL,
  `status` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `io_time` datetime NULL,
  `product_id` int(11) NULL,
  `unit` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `user_id` int(11) NULL,
  `pack_rate` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Sheet` VALUES
(1,7307,'LAB-S1','out','normal',7307,7501,4,1,'finish','2026-12-01 10:00:00',1,'件',1,'4'),
(2,7307,'LAB-S1','in','normal',7307,7501,4,1,'finish','2026-12-01 10:00:00',1,'件',1,'4'),
(3,7307,'LAB-S3','in','return',7307,7501,-1,1,'finish','2026-12-01 10:00:00',1,NULL,1,'4'),
(4,7307,'LAB-S4','out','normal',7307,7501,0,1,'init','2026-12-01 10:00:00',1,'件',1,'4'),
(5,7307,'LAB-S5','out','normal',7307,7501,4,1,'finish','2026-12-01 10:00:00',1,'件',1,'4'),
(9000,7408,'LAB-S9000','out','normal',7307,7501,4,1,'finish','2026-12-01 10:00:00',1,'件',1,'4');
CREATE TABLE `SheetItem` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `sheet_id` int(11) NULL,
  `product_id` int(11) NULL,
  `batchno` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `count` int(11) NULL,
  `unitcount` int(11) NULL,
  `pack_rate` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `SheetItem` VALUES
(1,7307,1,1,'B1',4,1,'4'),
(2,7307,2,1,'B1',4,1,'4'),
(3,7307,3,1,'B1',-1,1,'4'),
(4,7307,4,1,'B1',0,1,'4'),
(5,7307,5,1,'B1',3,1,'4'),
(9000,7408,9000,1,'B1',4,1,'4');
CREATE TABLE `SheetDetail` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `sheet_id` int(11) NULL,
  `product_id` int(11) NULL,
  `code` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `batchno` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `count` int(11) NULL,
  `pack_level` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pack_rate` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `io_time` datetime NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `SheetDetail` VALUES
(1,7307,1,1,'LAB-X1','B1',4,'box','4','2026-12-01 10:00:00'),
(2,7307,2,1,'LAB-X1','B1',4,'box','4','2026-12-01 10:00:00'),
(3,7307,3,1,'LAB-X1','B1',-1,'box','4','2026-12-01 10:00:00'),
(4,7307,4,1,'LAB-X1','B1',0,'box','4','2026-12-01 10:00:00'),
(5,7307,5,1,'LAB-X2','B1',4,'box','6','2026-12-01 10:00:00'),
(9000,7408,9000,1,'LAB-X1','B1',4,'box','4','2026-12-01 10:00:00');
CREATE TABLE `Stock` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `product_id` int(11) NULL,
  `count` int(11) NULL,
  `incount` int(11) NULL,
  `outcount` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Stock` VALUES
(1,7307,1,4,6,2),
(2,7307,2,-2,6,2),
(9000,7408,1,1,6,2);
CREATE TABLE `StockItem` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `product_id` int(11) NULL,
  `batchno` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `count` int(11) NULL,
  `incount` int(11) NULL,
  `outcount` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `StockItem` VALUES
(1,7307,1,'B1',4,6,2),
(2,7307,2,'B1',-2,6,2),
(3,7307,1,NULL,1,6,2),
(9000,7408,1,'B1',1,6,2);
CREATE TABLE `StockDetail` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `product_id` int(11) NULL,
  `batchno` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `code` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `count` int(11) NULL,
  `incount` int(11) NULL,
  `outcount` int(11) NULL,
  `pack_level` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pack_rate` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `StockDetail` VALUES
(1,7307,1,'B1','LAB-U2',4,6,2,'box','4'),
(2,7307,2,'B1','LAB-U3',-2,6,2,'box','4'),
(3,7307,1,NULL,'LAB-U4',1,6,2,'box','4'),
(4,7307,1,'B1','LAB-U5',1,6,2,'box','4'),
(9000,7408,1,'B1','LAB-U9001',1,6,2,'box','4');
CREATE TABLE `Sails` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `sheet_type` int(11) NULL,
  `name` varchar(45) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `start_time` datetime NULL,
  `end_time` datetime NULL,
  `policy_type` int(11) NULL,
  `status` int(11) NULL,
  `delete` tinyint(4) NULL,
  `srule_id` int(11) NULL,
  `product_id` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Sails` VALUES
(1,7307,4,'LAB-1','2026-12-01 10:00:00','2026-12-31 10:00:00',1,1,0,1,1),
(2,7307,1,'LAB-2','2026-12-01 10:00:00','2026-12-31 10:00:00',1,1,0,2,1),
(9000,7408,1,'LAB-9000','2026-12-01 10:00:00','2026-12-31 10:00:00',1,1,0,9000,1);
CREATE TABLE `SailsDetail` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `sails_id` int(11) NULL,
  `sails_sheet_id` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `SailsDetail` VALUES
(1,7307,1,1),
(2,7307,2,1),
(9000,7408,1,1);
CREATE TABLE `SailsPolicy` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `sails_id` int(11) NULL,
  `prize_id` int(11) NULL,
  `win_rate` float NULL,
  `carton` int(11) NULL,
  `prize_quota` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `SailsPolicy` VALUES
(1,7307,1,1,0.123456789,1,1),
(2,7307,2,1,0.123456789,1,1),
(9000,7408,1,1,0.123456789,1,1);
CREATE TABLE `Prize` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `type` int(11) NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `delete` tinyint(4) NULL,
  `create_date` datetime NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Prize` VALUES
(1,7307,1,'LAB-1',0,'2026-12-01 10:00:00'),
(2,7307,1,'LAB-2',1,'2026-12-01 10:00:00'),
(9000,7408,1,'LAB-9000',0,'2026-12-01 10:00:00');
CREATE TABLE `RateDistPlan` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `sails_id` int(11) NULL,
  `prize_id` int(11) NULL,
  `win_rate` float NULL,
  `prize_count` int(11) NULL,
  `code_count` int(11) NULL,
  `qry_count` int(11) NULL,
  `win_count` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `RateDistPlan` VALUES
(1,7307,1,1,0.123456789,1,1,1,1),
(2,7307,2,1,0.123456789,1,1,1,1),
(9000,7408,1,1,0.123456789,1,1,1,1);
CREATE TABLE `SRule` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `sails_id` int(11) NULL,
  `delete` tinyint(4) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `SRule` VALUES
(1,7307,'LAB-1',1,0),
(2,7307,'LAB-2',2,0),
(9000,7408,'LAB-9000',1,0);
CREATE TABLE `SRuleDetail` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `srule_id` int(11) NULL,
  `prize_id` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `SRuleDetail` VALUES
(1,7307,1,1),
(2,7307,1,1),
(9000,7408,1,1);
CREATE TABLE `SailsScanLog` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `code` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `awardSailsID` int(11) NULL,
  `product_id` int(11) NULL,
  `win` int(11) NULL,
  `create_time` datetime NULL,
  `proc` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `SailsScanLog` VALUES
(1,7307,'LAB-A1',1,1,1,'2026-12-01 10:00:00',1),
(2,7307,'LAB-A1',1,1,1,'2026-12-01 10:00:00',1),
(3,7307,'LAB-A9',1,1,0,'2026-12-01 10:00:00',1),
(4,7307,'LAB-A9',1,1,0,'2026-12-01 10:00:00',1),
(9000,7408,'LAB-A9',1,1,0,'2026-12-01 10:00:00',1);
CREATE TABLE `SailsCodeQuery` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NOT NULL,
  `sails_id` int(11) NOT NULL,
  `code` varchar(45) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `policy_type` tinyint(4) NULL,
  `win` tinyint(4) NOT NULL,
  `create_time` datetime NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `SailsCodeQuery` VALUES
(1,7307,1,'LAB-A1',1,1,'2026-12-01 10:00:00'),
(2,7307,2,'LAB-A1',1,1,'2026-12-01 10:00:00'),
(9000,7408,1,'LAB-A1',1,1,'2026-12-01 10:00:00');
CREATE TABLE `Winner` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `code` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `point_id` int(11) NULL,
  `prize_id` int(11) NULL,
  `prize_type` tinyint(4) NULL,
  `win_date` datetime NULL,
  `fetch_date` datetime NULL,
  `status` int(11) NULL,
  `amount` float NULL,
  `delete` tinyint(4) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Winner` VALUES
(1,7307,'LAB-A1',1,1,1,'2026-12-01 10:00:00',NULL,1,1.2034567,0),
(2,7307,'LAB-A2',1,1,1,'2026-12-01 10:00:00','2026-12-02 11:00:00',2,1.2034567,0),
(3,7307,'LAB-A3',1,1,1,'2026-12-01 10:00:00','2026-12-02 11:00:00',3,1.2034567,0),
(4,7307,'LAB-A4',1,1,1,'2026-12-01 10:00:00','2026-12-02 11:00:00',4,1.2034567,0),
(9000,7408,'LAB-A9000',1,1,1,'2026-12-01 10:00:00','2026-12-02 11:00:00',9000,1.2034567,0);
CREATE TABLE `FailCodeRecords` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NOT NULL,
  `code` varchar(200) CHARACTER SET latin1 COLLATE latin1_swedish_ci NOT NULL,
  `prize_id` int(11) NOT NULL,
  `create_date` datetime NULL,
  `valid` tinyint(4) NOT NULL,
  `prize_type` tinyint(255) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `FailCodeRecords` VALUES
(1,7307,'LAB-A1',1,'2026-12-01 10:00:00',1,1),
(2,7307,'LAB-A1',1,'2026-12-01 10:00:00',1,1),
(9000,7408,'LAB-A1',1,'2026-12-01 10:00:00',1,1);
CREATE TABLE `wx_mch_pay_log` (
  `id` int(10) unsigned NOT NULL,
  `mock_scope` int(11) NOT NULL,
  `created_at` datetime NULL,
  `code` varchar(32) CHARACTER SET utf8 COLLATE utf8_general_ci NULL,
  `trade_no` varchar(32) CHARACTER SET utf8 COLLATE utf8_general_ci NULL,
  `mch_id` varchar(32) CHARACTER SET utf8 COLLATE utf8_general_ci NULL,
  `amount` int(11) NULL,
  `payment_time` datetime NULL,
  `status` tinyint(4) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`mock_scope`,id)
) ENGINE=InnoDB;
INSERT INTO `wx_mch_pay_log` VALUES
(3100000001,7307,'2026-12-01 10:00:00','LAB-A1','LAB-T1','LAB-M1',123,NULL,1),
(3100000002,7307,'2026-12-01 10:00:00','LAB-A1','LAB-T1','LAB-M1',123,'2026-12-02 11:01:00',0),
(3100000003,7307,'2026-12-01 10:00:00','LAB-A1','LAB-T3','LAB-M1',123,NULL,9),
(3100000004,7307,'2026-12-01 10:00:00','LAB-A1','LAB-T4','LAB-M1',123,NULL,2),
(3100009000,7408,'2026-12-01 10:00:00','LAB-A1','LAB-T9000','LAB-M2',123,NULL,9);
CREATE TABLE `t_activity_user` (
  `id` int(11) NOT NULL,
  `mock_scope` int(11) NOT NULL,
  `type` int(11) NOT NULL,
  `parent_id` int(11) NULL,
  `channel_id` int(11) NULL,
  `del_flag` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`mock_scope`,id)
) ENGINE=InnoDB;
INSERT INTO `t_activity_user` VALUES
(1,7307,2,0,1,0),
(2,7307,3,1,1,1),
(9000,7408,3,1,1,0);
CREATE TABLE `t_activity_channel` (
  `id` int(11) NOT NULL,
  `mock_scope` int(11) NOT NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `region_id` int(11) NULL,
  `del_flag` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`mock_scope`,id)
) ENGINE=InnoDB;
INSERT INTO `t_activity_channel` VALUES
(1,7307,'LAB-1',1,0),
(2,7307,'LAB-2',1,1),
(9000,7408,'LAB-9000',1,0);
CREATE TABLE `t_activity_region` (
  `id` int(11) NOT NULL,
  `mock_scope` int(11) NOT NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `del_flag` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`mock_scope`,id)
) ENGINE=InnoDB;
INSERT INTO `t_activity_region` VALUES
(1,7307,'LAB-1',0),
(2,7307,'LAB-2',1),
(9000,7408,'LAB-9000',0);
CREATE TABLE `t_activity_writeoff_channel` (
  `id` int(11) NOT NULL,
  `mock_scope` int(11) NOT NULL,
  `activity_user_id` int(11) NOT NULL,
  `channel_id` int(11) NOT NULL,
  `del_flag` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`mock_scope`,id)
) ENGINE=InnoDB;
INSERT INTO `t_activity_writeoff_channel` VALUES
(1,7307,2,1,0),
(2,7307,2,1,1),
(9000,7408,2,1,0);
CREATE TABLE `t_activity_exchange_record` (
  `id` int(11) NOT NULL,
  `mock_scope` int(11) NOT NULL,
  `shop_id` varchar(5) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `winner_id` int(11) NOT NULL,
  `code` varchar(50) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `prize_id` int(11) NOT NULL,
  `status` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `del_flag` int(11) NULL,
  `create_time` datetime NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`mock_scope`,id)
) ENGINE=InnoDB;
INSERT INTO `t_activity_exchange_record` VALUES
(1,7307,'00001',1,'LAB-A1',1,'1',0,'2026-12-01 10:00:00'),
(2,7307,'00001',1,'LAB-A1',1,'cancel',1,'2026-12-01 10:00:00'),
(9000,7408,'09000',1,'LAB-A1',1,'cancel',0,'2026-12-01 10:00:00');
CREATE TABLE `t_activity_order` (
  `id` int(11) NOT NULL,
  `mock_scope` int(11) NOT NULL,
  `order_no` varchar(50) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `shop_id` varchar(5) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `salesman_id` varchar(5) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NULL,
  `status` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NULL,
  `del_flag` int(11) NULL,
  `create_time` datetime NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`mock_scope`,id)
) ENGINE=InnoDB;
INSERT INTO `t_activity_order` VALUES
(1,7307,'LAB-DUP','00001','00002','1',0,'2026-12-01 10:00:00'),
(2,7307,'LAB-DUP','00001','00002','cancel',1,'2026-12-01 10:00:00'),
(9000,7408,'LAB-DUP','09000','00002','cancel',0,'2026-12-01 10:00:00');
CREATE TABLE `t_activity_order_item` (
  `id` int(11) NOT NULL,
  `mock_scope` int(11) NOT NULL,
  `order_id` int(11) NOT NULL,
  `code` varchar(50) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `prize_id` int(11) NOT NULL,
  `del_flag` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`mock_scope`,id)
) ENGINE=InnoDB;
INSERT INTO `t_activity_order_item` VALUES
(1,7307,1,'LAB-A1',1,0),
(2,7307,2,'LAB-A1',1,1),
(3,7307,99,'LAB-A1',1,0),
(9000,7408,9000,'LAB-A1',1,0);
CREATE TABLE `Point` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `delete` tinyint(4) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Point` VALUES
(1,7307,0),
(2,7307,0),
(9000,7408,0);
CREATE TABLE `WriteOffDetail` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `write_off_id` int(11) NULL,
  `winner_id` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `WriteOffDetail` VALUES
(1,7307,1,1),
(2,7307,1,1),
(9000,7408,1,1);
CREATE TABLE `WriteOffItem` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NOT NULL,
  `point_id` int(11) NOT NULL,
  `prize_id` int(11) NOT NULL,
  `count` int(11) NOT NULL,
  `status` int(11) NOT NULL,
  `create_date` datetime NOT NULL,
  `writeoff_date` datetime NULL,
  `user_id` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `WriteOffItem` VALUES
(1,7307,1,1,4,1,'2026-12-01 10:00:00','2026-12-01 10:00:00',1),
(2,7307,1,1,4,1,'2026-12-01 10:00:00','2026-12-01 10:00:00',1),
(9000,7408,1,1,4,1,'2026-12-01 10:00:00','2026-12-01 10:00:00',1);
CREATE TABLE `User` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  PRIMARY KEY(id),
  KEY ix_scope (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `User` VALUES
(1,7307),
(9000,7408);
