-- Only on a freshly allocated Lab source. No original sample payload is copied.
CREATE DATABASE hwjy_g1_synthetic CHARACTER SET utf8mb4 COLLATE utf8mb4_bin;
USE hwjy_g1_synthetic;
CREATE TABLE Product (
  id INT NOT NULL PRIMARY KEY, company_id INT NOT NULL, name VARCHAR(120) NOT NULL,
  pcode VARCHAR(48) NOT NULL, time DATETIME NOT NULL
) ENGINE=InnoDB;
CREATE TEMPORARY TABLE digits_a (n INT PRIMARY KEY);
INSERT INTO digits_a VALUES (0),(1),(2),(3),(4),(5),(6),(7),(8),(9);
CREATE TEMPORARY TABLE digits_b AS SELECT n FROM digits_a;
CREATE TEMPORARY TABLE digits_c AS SELECT n FROM digits_a;
INSERT INTO Product
SELECT id,7307,CONCAT('Synthetic-',id),LPAD(id,8,'0'),'2024-06-30 00:00:00'
FROM (SELECT 1+a.n+10*b.n+100*c.n id FROM digits_a a CROSS JOIN digits_b b CROSS JOIN digits_c c) numbers;
