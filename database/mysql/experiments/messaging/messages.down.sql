-- Isolated empty verification schema only. Abort before any DDL on data or identity mismatch.
SET @g2_safe = IF(DATABASE()='hwjy_g2_test' AND CURRENT_USER()='g2_migrate@%'
  AND EXISTS (SELECT 1 FROM g2_test_identity WHERE instance_uuid=@@server_uuid AND port=@@port)
  AND NOT EXISTS (SELECT 1 FROM pub_outbox) AND NOT EXISTS (SELECT 1 FROM pub_inbox),
  'DROP TABLE pub_inbox, pub_outbox', 'INVALID G2 ROLLBACK REFUSED');
PREPARE g2_rollback FROM @g2_safe;
EXECUTE g2_rollback;
DEALLOCATE PREPARE g2_rollback;
