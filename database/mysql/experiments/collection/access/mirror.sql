CREATE DATABASE hwjy_nd_mirror CHARACTER SET utf8mb4 COLLATE utf8mb4_bin;
USE hwjy_nd_mirror;
CREATE TABLE `Company` (
  `id` int(11) NOT NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `p_str` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `sname` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `address` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `telephone` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `email` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `imgs` varchar(2000) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `linkphone` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `logo` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `website` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `linkman` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `active` int(11) NULL,
  `builtin` int(11) NOT NULL,
  `level` int(11) NULL,
  `delete` int(11) NOT NULL,
  `v` int(11) NOT NULL,
  `v_time` datetime NULL,
  `code` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `range` varchar(2000) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `certificate` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `product` varchar(2000) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `p_color` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `p_colors` varchar(2000) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `p_welcome` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `p_name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `p_logo` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `p_welcome_switch` int(11) NULL,
  `p_name_switch` int(11) NULL,
  `p_logo_switch` int(11) NULL,
  `gencodeSerialNo` bigint(20) NULL,
  `disable_ids` varchar(2000) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `rule` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `prize_types` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `rebate` int(11) NULL,
  `fake_threshold` int(11) NOT NULL,
  `isauto` int(11) NULL,
  `ischeck` int(11) NULL,
  PRIMARY KEY(id)
) ENGINE=InnoDB;
INSERT INTO `Company` (`id`,`sname`,`active`,`builtin`,`delete`,`v`,`fake_threshold`) SELECT IF(`id`=7307,8308,`id`),`sname`,`active`,0,`delete`,0,0 FROM hwjy_nd_sandbox.`Company`;
CREATE TABLE `Product` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `catgory_id` int(11) NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pcode` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `time` datetime NULL,
  `img` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `spec` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `attrs` varchar(10000) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pack_level` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pack_rate` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pure` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `remark` varchar(2000) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `delete` int(11) NOT NULL,
  `catgory_str` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `product_id` int(11) NULL,
  `is_checked` int(11) NULL,
  PRIMARY KEY(id),
  KEY read_path_402 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Product` (`id`,`company_id`,`catgory_id`,`name`,`pcode`,`time`,`spec`,`pack_level`,`pack_rate`,`pure`,`delete`,`is_checked`) SELECT IF(id=6,61,id),IF(`company_id`=7307,8308,`company_id`),`catgory_id`,`name`,CONCAT('B-',`pcode`),`time`,`spec`,`pack_level`,`pack_rate`,`pure`,`delete`,`is_checked` FROM hwjy_nd_sandbox.`Product`;
CREATE TABLE `Distributer` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `company_p_id` int(11) NULL,
  `company_b_id` int(11) NULL,
  `dcatgory_id` int(11) NULL,
  `p_str` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `linkman` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `phone` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `logo` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `address` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `status` int(11) NULL,
  `dcatgory_str` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `delete` int(11) NOT NULL,
  `link_attrs` varchar(2000) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `info_attrs` varchar(2000) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `area` varchar(2000) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `belong` int(11) NULL,
  `province` varchar(45) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `city` varchar(45) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `county` varchar(45) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `relationstr` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `shopname` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `businessnumber` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  PRIMARY KEY(id),
  KEY read_path_403 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Distributer` (`id`,`company_id`,`company_p_id`,`company_b_id`,`dcatgory_id`,`name`,`status`,`delete`,`area`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`company_p_id`,`company_b_id`,`dcatgory_id`,`name`,`status`,`delete`,`area` FROM hwjy_nd_sandbox.`Distributer`;
CREATE TABLE `Catgory` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `parent_id` int(11) NULL,
  `name` varchar(45) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  PRIMARY KEY(id),
  KEY read_path_404 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Catgory` (`id`,`company_id`,`parent_id`,`name`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`parent_id`,`name` FROM hwjy_nd_sandbox.`Catgory`;
CREATE TABLE `DCatgory` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `parent_id` int(11) NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `description` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  PRIMARY KEY(id),
  KEY read_path_405 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `DCatgory` (`id`,`company_id`,`parent_id`,`name`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`parent_id`,`name` FROM hwjy_nd_sandbox.`DCatgory`;
CREATE TABLE `ApplyCode` (
  `id` int(11) NOT NULL,
  `name` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `orderNo` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `companyID` int(11) NULL,
  `companyName` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `amount` int(11) NULL,
  `codetype` int(11) NULL,
  `memo` varchar(3000) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `phone` varchar(20) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `status` int(11) NULL,
  `downloadUrl` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `createTime` datetime NULL,
  `brandUrl` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `virtual` int(11) NULL,
  `ignore` int(11) NULL,
  `parentID` int(11) NULL,
  `ruleID` int(11) NULL,
  `cfgName` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `gencodeTime` datetime NULL,
  `statusReason` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `info` varchar(1024) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  PRIMARY KEY(id),
  KEY read_path_406 (`companyID`,id)
) ENGINE=InnoDB;
INSERT INTO `ApplyCode` (`id`,`orderNo`,`companyID`,`amount`,`status`,`createTime`,`parentID`,`ruleID`) SELECT `id`,`orderNo`,IF(`companyID`=7307,8308,`companyID`),`amount`,`status`,`createTime`,`parentID`,`ruleID` FROM hwjy_nd_sandbox.`ApplyCode`;
CREATE TABLE `ApplyCodeCfgRule` (
  `id` int(11) NOT NULL,
  `cfgName` varchar(256) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `companyID` int(11) NULL,
  `type` int(11) NULL,
  `length` int(11) NULL,
  `prefix` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `suffix` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `url` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `brandid` int(11) NULL,
  `pkgCapcity` int(11) NULL,
  `serialno` int(11) NULL,
  `serialnoLen` int(11) NULL,
  `serialnoType` int(11) NULL,
  `formatTmpl` varchar(512) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `status` int(11) NULL,
  `exinfo` varchar(1024) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `coderSrc` int(11) NULL,
  `codeAmountPerOrd` int(11) NULL,
  `orderAmount` int(11) NULL,
  `configed` int(11) NULL,
  `createTime` datetime NULL,
  `exJsonConfig` json NULL,
  `separatedChar` varchar(10) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  PRIMARY KEY(id),
  KEY read_path_407 (`companyID`,id)
) ENGINE=InnoDB;
INSERT INTO `ApplyCodeCfgRule` (`id`,`companyID`,`type`,`length`,`status`,`createTime`) SELECT `id`,IF(`companyID`=7307,8308,`companyID`),`type`,`length`,`status`,`createTime` FROM hwjy_nd_sandbox.`ApplyCodeCfgRule`;
CREATE TABLE `GenCodeResult` (
  `id` int(11) NOT NULL,
  `orderID` int(11) NULL,
  `orderNo` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `companyID` int(11) NULL,
  `codelen` int(11) NULL,
  `factorA` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `factorB` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `factorC` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `factorMin` bigint(20) NULL,
  `factorMax` bigint(20) NULL,
  `createTime` datetime NULL,
  `lengthTotal` int(11) NULL,
  `cfgID` int(11) NULL,
  `url` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `bindUrl` int(11) NULL,
  `baseCode` int(11) NULL,
  `idx` int(11) NULL,
  PRIMARY KEY(id),
  KEY read_path_408 (`companyID`,id)
) ENGINE=InnoDB;
INSERT INTO `GenCodeResult` (`id`,`orderID`,`companyID`,`codelen`,`createTime`,`cfgID`,`idx`) SELECT `id`,`orderID`,IF(`companyID`=7307,8308,`companyID`),`codelen`,`createTime`,`cfgID`,`idx` FROM hwjy_nd_sandbox.`GenCodeResult`;
CREATE TABLE `PTask` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `product_id` int(11) NULL,
  `ptorder` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `prod_time` datetime NULL,
  `check_time` datetime NULL,
  `pack_time` datetime NULL,
  `create_time` datetime NULL,
  `batchno` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pack_level` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pack_rate` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pure` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `count` int(11) NULL,
  `status` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `team` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `check_man` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `technique` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `line_id` int(11) NULL,
  `filepath` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `user_id` int(11) NULL,
  `unitcount` int(11) NULL,
  `remark` varchar(2000) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  PRIMARY KEY(id),
  KEY read_path_409 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `PTask` (`id`,`company_id`,`product_id`,`ptorder`,`pack_time`,`batchno`,`pack_level`,`pack_rate`,`count`,`status`,`line_id`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`product_id`,`ptorder`,`pack_time`,`batchno`,`pack_level`,`pack_rate`,`count`,`status`,`line_id` FROM hwjy_nd_sandbox.`PTask`;
CREATE TABLE `CodeRelation` (
  `id` int(11) NOT NULL,
  `code` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `parent_id` int(11) NULL,
  `ptask_id` int(11) NULL,
  `count` int(11) NULL,
  `acode` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `bcode` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `ccode` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `unpack` int(11) NULL,
  PRIMARY KEY(id),
  KEY read_path_410 (`ptask_id`,id)
) ENGINE=InnoDB;
INSERT INTO `CodeRelation` (`id`,`code`,`parent_id`,`ptask_id`,`count`,`acode`,`bcode`,`unpack`) SELECT `id`,`code`,`parent_id`,`ptask_id`,`count`,`acode`,`bcode`,`unpack` FROM hwjy_nd_sandbox.`CodeRelation`;
CREATE TABLE `Line` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `line_id` int(11) NULL,
  `serial` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `key` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `status` int(11) NULL,
  `user_id` int(11) NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `department` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `owner` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `bind_time` datetime NULL,
  `devicetype` int(11) NULL,
  PRIMARY KEY(id),
  KEY read_path_411 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Line` (`id`,`company_id`,`line_id`,`status`,`bind_time`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`line_id`,`status`,`bind_time` FROM hwjy_nd_sandbox.`Line`;
CREATE TABLE `Sheet` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `sorder` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `create_time` datetime NULL,
  `type` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `subtype` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `from_id` int(11) NULL,
  `to_id` int(11) NULL,
  `count` int(11) NULL,
  `ptask_id` int(11) NULL,
  `status` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `io_time` datetime NULL,
  `product_id` int(11) NULL,
  `remark` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `unit` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `filepath` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `user_id` int(11) NULL,
  `filename` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `prizeignore` int(11) NULL,
  `prized` int(11) NULL,
  `unitcount` int(11) NULL,
  `clean` varchar(45) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pack_rate` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `line_id` int(11) NULL,
  PRIMARY KEY(id),
  KEY read_path_412 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Sheet` (`id`,`company_id`,`sorder`,`type`,`subtype`,`from_id`,`to_id`,`count`,`ptask_id`,`status`,`io_time`,`product_id`,`unit`,`user_id`,`pack_rate`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`sorder`,`type`,`subtype`,`from_id`,`to_id`,`count`,`ptask_id`,`status`,`io_time`,`product_id`,`unit`,`user_id`,`pack_rate` FROM hwjy_nd_sandbox.`Sheet`;
CREATE TABLE `SheetItem` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `sheet_id` int(11) NULL,
  `product_id` int(11) NULL,
  `batchno` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `count` int(11) NULL,
  `pack_rate` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `unitcount` int(11) NULL,
  PRIMARY KEY(id),
  KEY read_path_413 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `SheetItem` (`id`,`company_id`,`sheet_id`,`product_id`,`batchno`,`count`,`pack_rate`,`unitcount`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`sheet_id`,`product_id`,`batchno`,`count`,`pack_rate`,`unitcount` FROM hwjy_nd_sandbox.`SheetItem`;
CREATE TABLE `SheetDetail` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `sheet_id` int(11) NULL,
  `product_id` int(11) NULL,
  `code` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `batchno` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `create_time` datetime NULL,
  `count` int(11) NULL,
  `pack_level` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pack_rate` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pure` int(11) NULL,
  `stock_count` int(11) NULL,
  `io_time` datetime NULL,
  PRIMARY KEY(id),
  KEY read_path_414 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `SheetDetail` (`id`,`company_id`,`sheet_id`,`product_id`,`code`,`batchno`,`count`,`pack_level`,`pack_rate`,`io_time`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`sheet_id`,`product_id`,`code`,`batchno`,`count`,`pack_level`,`pack_rate`,`io_time` FROM hwjy_nd_sandbox.`SheetDetail`;
CREATE TABLE `Stock` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `product_id` int(11) NULL,
  `count` int(11) NULL,
  `incount` int(11) NULL,
  `outcount` int(11) NULL,
  PRIMARY KEY(id),
  KEY read_path_415 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Stock` (`id`,`company_id`,`product_id`,`count`,`incount`,`outcount`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`product_id`,`count`,`incount`,`outcount` FROM hwjy_nd_sandbox.`Stock`;
CREATE TABLE `StockItem` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `product_id` int(11) NULL,
  `batchno` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `count` int(11) NULL,
  `incount` int(11) NULL,
  `outcount` int(11) NULL,
  PRIMARY KEY(id),
  KEY read_path_416 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `StockItem` (`id`,`company_id`,`product_id`,`batchno`,`count`,`incount`,`outcount`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`product_id`,`batchno`,`count`,`incount`,`outcount` FROM hwjy_nd_sandbox.`StockItem`;
CREATE TABLE `StockDetail` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `product_id` int(11) NULL,
  `batchno` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `code` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `count` int(11) NULL,
  `incount` int(11) NULL,
  `outcount` int(11) NULL,
  `pure` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pack_level` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `pack_rate` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  PRIMARY KEY(id),
  KEY read_path_417 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `StockDetail` (`id`,`company_id`,`product_id`,`batchno`,`code`,`count`,`incount`,`outcount`,`pack_level`,`pack_rate`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`product_id`,`batchno`,`code`,`count`,`incount`,`outcount`,`pack_level`,`pack_rate` FROM hwjy_nd_sandbox.`StockDetail`;
CREATE TABLE `User` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `nickname` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `username` varchar(50) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `avatar` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `email` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `phone` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `password` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `level` int(11) NULL,
  `active` int(11) NULL,
  `last_login` datetime NULL,
  `sex` int(11) NULL,
  `builtin` int(11) NULL,
  `position` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `department` varchar(45) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `role_id` int(11) NULL,
  `delete` int(11) NOT NULL,
  `remark` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `create_time` datetime NULL,
  `usertype` int(11) NULL,
  PRIMARY KEY(id),
  KEY read_path_440 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `User` (`id`,`company_id`,`delete`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),0 FROM hwjy_nd_sandbox.`User`;
CREATE TABLE `Sails` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `sheet_type` int(11) NULL,
  `name` varchar(45) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `start_time` datetime NULL,
  `end_time` datetime NULL,
  `policy_type` int(11) NULL,
  `rebate` tinyint(4) NULL,
  `rebate_min` int(11) NULL,
  `rebate_max` int(11) NULL,
  `status` int(11) NULL,
  `create_time` datetime NULL,
  `user_id` int(11) NULL,
  `remark` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `delete` tinyint(4) NULL,
  `srule_id` int(11) NULL,
  `product_id` int(11) NULL,
  `sheet_start` datetime NULL,
  `sheet_end` datetime NULL,
  `areas` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `win_list` varchar(10000) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `next_index` int(11) NULL,
  PRIMARY KEY(id),
  KEY read_path_418 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Sails` (`id`,`company_id`,`sheet_type`,`name`,`start_time`,`end_time`,`policy_type`,`status`,`delete`,`srule_id`,`product_id`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`sheet_type`,`name`,`start_time`,`end_time`,`policy_type`,`status`,`delete`,`srule_id`,`product_id` FROM hwjy_nd_sandbox.`Sails`;
CREATE TABLE `SailsDetail` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `sails_id` int(11) NULL,
  `sails_sheet_id` int(11) NULL,
  PRIMARY KEY(id),
  KEY read_path_419 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `SailsDetail` (`id`,`company_id`,`sails_id`,`sails_sheet_id`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`sails_id`,`sails_sheet_id` FROM hwjy_nd_sandbox.`SailsDetail`;
CREATE TABLE `SailsPolicy` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `sails_id` int(11) NULL,
  `prize_id` int(11) NULL,
  `win_rate` float NULL,
  `carton` int(11) NULL,
  `prize_quota` int(11) NULL,
  PRIMARY KEY(id),
  KEY read_path_420 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `SailsPolicy` (`id`,`company_id`,`sails_id`,`prize_id`,`win_rate`,`carton`,`prize_quota`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`sails_id`,`prize_id`,`win_rate`,`carton`,`prize_quota` FROM hwjy_nd_sandbox.`SailsPolicy`;
CREATE TABLE `Prize` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `type` int(11) NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `description` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `user_id` int(11) NULL,
  `remark` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `delete` tinyint(4) NULL,
  `create_date` datetime NULL,
  PRIMARY KEY(id),
  KEY read_path_421 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Prize` (`id`,`company_id`,`type`,`name`,`delete`,`create_date`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`type`,`name`,`delete`,`create_date` FROM hwjy_nd_sandbox.`Prize`;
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
  KEY read_path_422 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `RateDistPlan` (`id`,`company_id`,`sails_id`,`prize_id`,`win_rate`,`prize_count`,`code_count`,`qry_count`,`win_count`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`sails_id`,`prize_id`,`win_rate`,`prize_count`,`code_count`,`qry_count`,`win_count` FROM hwjy_nd_sandbox.`RateDistPlan`;
CREATE TABLE `SRule` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `description` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `remark` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `create_time` datetime NULL,
  `user_id` int(11) NULL,
  `delete` tinyint(4) NULL,
  `attach` tinyint(4) NULL,
  `sails_id` int(11) NULL,
  PRIMARY KEY(id),
  KEY read_path_423 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `SRule` (`id`,`company_id`,`name`,`delete`,`sails_id`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`name`,`delete`,`sails_id` FROM hwjy_nd_sandbox.`SRule`;
CREATE TABLE `SRuleDetail` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `srule_id` int(11) NULL,
  `prize_id` int(11) NULL,
  PRIMARY KEY(id),
  KEY read_path_424 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `SRuleDetail` (`id`,`company_id`,`srule_id`,`prize_id`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`srule_id`,`prize_id` FROM hwjy_nd_sandbox.`SRuleDetail`;
CREATE TABLE `SailsScanLog` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `code` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `openid` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `location` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `ip` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `province` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `city` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `win` int(11) NULL,
  `create_time` datetime NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `phone` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `sex` varchar(20) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `age` varchar(20) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `award` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `awardSailsID` int(11) NULL,
  `awardType` int(11) NULL,
  `proc` int(11) NULL,
  `product_id` int(11) NULL,
  `cdate` varchar(40) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `address` varchar(512) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `district` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `to_id` int(11) NULL,
  PRIMARY KEY(id),
  KEY read_path_425 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `SailsScanLog` (`id`,`company_id`,`code`,`win`,`create_time`,`awardSailsID`,`proc`,`product_id`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`code`,`win`,`create_time`,`awardSailsID`,`proc`,`product_id` FROM hwjy_nd_sandbox.`SailsScanLog`;
CREATE TABLE `SailsCodeQuery` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NOT NULL,
  `sails_id` int(11) NOT NULL,
  `code` varchar(45) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `openid` char(28) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `policy_type` tinyint(4) NULL,
  `win` tinyint(4) NOT NULL,
  `create_time` datetime NULL,
  `location` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `city` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `ip` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  PRIMARY KEY(id),
  KEY read_path_426 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `SailsCodeQuery` (`id`,`company_id`,`sails_id`,`code`,`policy_type`,`win`,`create_time`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`sails_id`,`code`,`policy_type`,`win`,`create_time` FROM hwjy_nd_sandbox.`SailsCodeQuery`;
CREATE TABLE `Winner` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `code` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `point_id` int(11) NULL,
  `prize_id` int(11) NULL,
  `prize_type` tinyint(4) NULL,
  `wx_sign` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `wx_name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `city` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `win_date` datetime NULL,
  `fetch_date` datetime NULL,
  `status` int(11) NULL,
  `amount` float NULL,
  `delete` tinyint(4) NULL,
  PRIMARY KEY(id),
  KEY read_path_427 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Winner` (`id`,`company_id`,`code`,`point_id`,`prize_id`,`prize_type`,`win_date`,`fetch_date`,`status`,`amount`,`delete`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`code`,`point_id`,`prize_id`,`prize_type`,`win_date`,`fetch_date`,`status`,`amount`,`delete` FROM hwjy_nd_sandbox.`Winner`;
CREATE TABLE `FailCodeRecords` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NOT NULL,
  `code` varchar(200) CHARACTER SET latin1 COLLATE latin1_swedish_ci NOT NULL,
  `reason` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `openid` varchar(200) CHARACTER SET latin1 COLLATE latin1_swedish_ci NULL,
  `create_date` datetime NULL,
  `valid` tinyint(4) NOT NULL,
  `prize_type` tinyint(255) NULL,
  `prize_id` int(11) NOT NULL,
  `amount` int(255) NULL,
  PRIMARY KEY(id),
  KEY read_path_428 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `FailCodeRecords` (`id`,`company_id`,`code`,`reason`,`create_date`,`valid`,`prize_type`,`prize_id`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`code`,'',`create_date`,`valid`,`prize_type`,`prize_id` FROM hwjy_nd_sandbox.`FailCodeRecords`;
CREATE TABLE `wx_mch_pay_log` (
  `id` int(10) unsigned NOT NULL,
  `created_at` datetime NULL,
  `updated_at` datetime NULL,
  `company_s_name` varchar(10) CHARACTER SET utf8 COLLATE utf8_general_ci NULL,
  `code` varchar(32) CHARACTER SET utf8 COLLATE utf8_general_ci NULL,
  `trade_no` varchar(32) CHARACTER SET utf8 COLLATE utf8_general_ci NULL,
  `app_id` varchar(32) CHARACTER SET utf8 COLLATE utf8_general_ci NULL,
  `mch_id` varchar(32) CHARACTER SET utf8 COLLATE utf8_general_ci NULL,
  `open_id` varchar(64) CHARACTER SET utf8 COLLATE utf8_general_ci NULL,
  `amount` int(11) NULL,
  `err_code` varchar(32) CHARACTER SET utf8 COLLATE utf8_general_ci NULL,
  `err_desc` varchar(128) CHARACTER SET utf8 COLLATE utf8_general_ci NULL,
  `payment_no` varchar(128) CHARACTER SET utf8 COLLATE utf8_general_ci NULL,
  `payment_time` datetime NULL,
  `status` tinyint(4) NULL,
  PRIMARY KEY(id)
) ENGINE=InnoDB;
INSERT INTO `wx_mch_pay_log` (`id`,`created_at`,`code`,`trade_no`,`mch_id`,`amount`,`payment_time`,`status`) SELECT `id`,`created_at`,`code`,`trade_no`,`mch_id`,`amount`,`payment_time`,`status` FROM hwjy_nd_sandbox.`wx_mch_pay_log`;
CREATE TABLE `t_activity_user` (
  `id` int(11) NOT NULL,
  `account` varchar(20) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `password` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `type` int(11) NOT NULL,
  `parent_id` int(11) NULL,
  `channel_id` int(11) NULL,
  `remark` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NULL,
  `address` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NULL,
  `del_flag` int(11) NULL,
  `create_id` int(11) NULL,
  `create_time` datetime NULL,
  `update_id` int(11) NULL,
  `update_time` datetime NULL,
  PRIMARY KEY(id)
) ENGINE=InnoDB;
INSERT INTO `t_activity_user` (`id`,`account`,`password`,`name`,`type`,`parent_id`,`channel_id`,`del_flag`) SELECT `id`,'','','',`type`,`parent_id`,`channel_id`,`del_flag` FROM hwjy_nd_sandbox.`t_activity_user`;
CREATE TABLE `t_activity_channel` (
  `id` int(11) NOT NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `remark` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NULL,
  `region_id` int(11) NULL,
  `del_flag` int(11) NULL,
  `create_id` int(11) NULL,
  `create_time` datetime NULL,
  `update_id` int(11) NULL,
  `update_time` datetime NULL,
  PRIMARY KEY(id)
) ENGINE=InnoDB;
INSERT INTO `t_activity_channel` (`id`,`name`,`region_id`,`del_flag`) SELECT `id`,`name`,`region_id`,`del_flag` FROM hwjy_nd_sandbox.`t_activity_channel`;
CREATE TABLE `t_activity_region` (
  `id` int(11) NOT NULL,
  `name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `remark` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NULL,
  `del_flag` int(11) NULL,
  `create_id` int(11) NULL,
  `create_time` datetime NULL,
  `update_id` int(11) NULL,
  `update_time` datetime NULL,
  PRIMARY KEY(id)
) ENGINE=InnoDB;
INSERT INTO `t_activity_region` (`id`,`name`,`del_flag`) SELECT `id`,`name`,`del_flag` FROM hwjy_nd_sandbox.`t_activity_region`;
CREATE TABLE `t_activity_writeoff_channel` (
  `id` int(11) NOT NULL,
  `activity_user_id` int(11) NOT NULL,
  `channel_id` int(11) NOT NULL,
  `del_flag` int(11) NULL,
  `create_id` int(11) NULL,
  `create_time` datetime NULL,
  `update_id` int(11) NULL,
  `update_time` datetime NULL,
  PRIMARY KEY(id)
) ENGINE=InnoDB;
INSERT INTO `t_activity_writeoff_channel` (`id`,`activity_user_id`,`channel_id`,`del_flag`) SELECT `id`,`activity_user_id`,`channel_id`,`del_flag` FROM hwjy_nd_sandbox.`t_activity_writeoff_channel`;
CREATE TABLE `t_activity_exchange_record` (
  `id` int(11) NOT NULL,
  `shop_id` varchar(5) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `winner_id` int(11) NOT NULL,
  `code` varchar(50) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `prize_id` int(11) NOT NULL,
  `status` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `del_flag` int(11) NULL,
  `create_id` int(11) NULL,
  `create_time` datetime NULL,
  `update_id` int(11) NULL,
  `update_time` datetime NULL,
  PRIMARY KEY(id)
) ENGINE=InnoDB;
INSERT INTO `t_activity_exchange_record` (`id`,`shop_id`,`winner_id`,`code`,`prize_id`,`status`,`del_flag`,`create_time`) SELECT `id`,`shop_id`,IF(id=2,8181,winner_id),`code`,`prize_id`,`status`,`del_flag`,`create_time` FROM hwjy_nd_sandbox.`t_activity_exchange_record`;
CREATE TABLE `t_activity_order` (
  `id` int(11) NOT NULL,
  `order_no` varchar(50) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `shop_id` varchar(5) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `salesman_id` varchar(5) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NULL,
  `status` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NULL,
  `remark` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NULL,
  `del_flag` int(11) NULL,
  `create_id` int(11) NULL,
  `create_time` datetime NULL,
  `update_id` int(11) NULL,
  `update_time` datetime NULL,
  PRIMARY KEY(id)
) ENGINE=InnoDB;
INSERT INTO `t_activity_order` (`id`,`order_no`,`shop_id`,`salesman_id`,`status`,`del_flag`,`create_time`) SELECT `id`,`order_no`,`shop_id`,`salesman_id`,`status`,`del_flag`,`create_time` FROM hwjy_nd_sandbox.`t_activity_order`;
CREATE TABLE `t_activity_order_item` (
  `id` int(11) NOT NULL,
  `order_id` int(11) NOT NULL,
  `code` varchar(50) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `prize_id` int(11) NOT NULL,
  `del_flag` int(11) NULL,
  `create_id` int(11) NULL,
  `create_time` datetime NULL,
  `update_id` int(11) NULL,
  `update_time` datetime NULL,
  PRIMARY KEY(id)
) ENGINE=InnoDB;
INSERT INTO `t_activity_order_item` (`id`,`order_id`,`code`,`prize_id`,`del_flag`) SELECT `id`,`order_id`,`code`,`prize_id`,`del_flag` FROM hwjy_nd_sandbox.`t_activity_order_item`;
CREATE TABLE `Point` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `name` varchar(45) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `username` varchar(45) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `password` varchar(45) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `linkman` varchar(45) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `phone` varchar(45) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `address` varchar(45) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `create_date` datetime NULL,
  `remark` varchar(45) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  `delete` tinyint(4) NULL,
  PRIMARY KEY(id),
  KEY read_path_437 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `Point` (`id`,`company_id`,`delete`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`delete` FROM hwjy_nd_sandbox.`Point`;
CREATE TABLE `WriteOffDetail` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NULL,
  `write_off_id` int(11) NULL,
  `winner_id` int(11) NULL,
  PRIMARY KEY(id),
  KEY read_path_438 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `WriteOffDetail` (`id`,`company_id`,`write_off_id`,`winner_id`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`write_off_id`,`winner_id` FROM hwjy_nd_sandbox.`WriteOffDetail`;
CREATE TABLE `WriteOffItem` (
  `id` int(11) NOT NULL,
  `company_id` int(11) NOT NULL,
  `prize_id` int(11) NOT NULL,
  `count` int(11) NOT NULL,
  `status` int(11) NOT NULL,
  `point_id` int(11) NOT NULL,
  `create_date` datetime NOT NULL,
  `user_id` int(11) NULL,
  `writeoff_date` datetime NULL,
  `remark` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NULL,
  PRIMARY KEY(id),
  KEY read_path_439 (`company_id`,id)
) ENGINE=InnoDB;
INSERT INTO `WriteOffItem` (`id`,`company_id`,`prize_id`,`count`,`status`,`point_id`,`create_date`,`user_id`,`writeoff_date`) SELECT `id`,IF(`company_id`=7307,8308,`company_id`),`prize_id`,`count`,`status`,`point_id`,`create_date`,`user_id`,`writeoff_date` FROM hwjy_nd_sandbox.`WriteOffItem`;
CREATE DATABASE hwjy_nd_volume CHARACTER SET utf8mb4 COLLATE utf8mb4_bin;
CREATE TABLE hwjy_nd_volume.Line LIKE hwjy_nd_sandbox.Line;
