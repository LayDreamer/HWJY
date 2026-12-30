-- Read only. No raw config, account, code, identity, trace, network data or request payload leaves the server.
USE hwjy_m02_main;
START TRANSACTION WITH CONSISTENT SNAPSHOT, READ ONLY;
SELECT CONCAT('list ',IF(h.OrgId=730602000000001,'A','B'),' ',h.Kind,' ',r.Status,' n=',COUNT(*),' revisions=',SUM(h.Revision))
FROM mkt_cd_head h JOIN mkt_cd_revision r ON r.DesignId=h.Id AND r.Revision=h.Revision
GROUP BY h.OrgId,h.Kind,r.Status ORDER BY h.OrgId,h.Kind,r.Status;
SELECT CONCAT('receipt ',Operation,' n=',COUNT(*)) FROM mkt_cd_receipt GROUP BY Operation ORDER BY Operation;
SELECT CONCAT('detail ',Operation,' n=',COUNT(*)) FROM mkt_cd_revision GROUP BY Operation ORDER BY Operation;
SELECT CONCAT('preview ',Result,' n=',COUNT(*)) FROM mkt_cd_access GROUP BY Result ORDER BY Result;
SELECT CONCAT('grants total=',COUNT(*),' revoked=',COALESCE(SUM(Revoked),0)) FROM mkt_cd_grant;
SELECT CONCAT('application operations ',SUBSTRING_INDEX(ApiPath,'/',-1),' status=',StatusCode,' ok=',CAST(Status AS UNSIGNED),' n=',COUNT(*))
FROM hwjy_m02_log.base_operation_log WHERE ApiPath LIKE '%campaign-design/%'
GROUP BY ApiPath,StatusCode,Status ORDER BY ApiPath,StatusCode,Status;
SELECT CONCAT('request log entries=',COUNT(*),' captured parameters=',COUNT(Params),' captured results=',COUNT(Result))
FROM hwjy_m02_log.base_operation_log WHERE ApiPath LIKE '%campaign-design/%';
SELECT CONCAT('previews successful audit entries=',COUNT(*),' preview database rows=',(SELECT COUNT(*) FROM mkt_cd_access))
FROM hwjy_m02_log.base_operation_log WHERE ApiPath LIKE '%campaign-design/preview' AND Status=1;
SELECT CONCAT('write successes incl. idempotent retries=',COUNT(*),' unique receipts=',(SELECT COUNT(*) FROM mkt_cd_receipt))
FROM hwjy_m02_log.base_operation_log WHERE ApiPath LIKE '%campaign-design/%' AND SUBSTRING_INDEX(ApiPath,'/',-1) IN ('edit','review','authorize') AND Status=1;
SELECT CONCAT('mkt inventory=',GROUP_CONCAT(table_name ORDER BY table_name))
FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name LIKE 'mkt%';
WITH violations AS (
  SELECT COUNT(*) AS n FROM mkt_cd_head h LEFT JOIN
    (SELECT DesignId,MIN(Revision) AS lowrev,MAX(Revision) AS highrev,COUNT(*) AS n FROM mkt_cd_revision GROUP BY DesignId) r
    ON h.Id=r.DesignId
    WHERE r.DesignId IS NULL OR r.lowrev<>1 OR r.highrev<>h.Revision OR r.n<>h.Revision
  UNION ALL
  SELECT COUNT(*) FROM mkt_cd_revision r LEFT JOIN mkt_cd_head h ON h.Id=r.DesignId
    WHERE h.Id IS NULL OR (SELECT COUNT(*) FROM mkt_cd_receipt c WHERE c.DesignId=r.DesignId AND c.Revision=r.Revision
      AND c.SubjectId=h.SubjectId AND c.OrgId=h.OrgId AND c.Operation=r.Operation AND c.ActorId=r.ActorId)<>1
  UNION ALL
  SELECT COUNT(*) FROM mkt_cd_receipt c LEFT JOIN mkt_cd_head h ON h.Id=c.DesignId
    LEFT JOIN mkt_cd_revision r ON r.DesignId=c.DesignId AND r.Revision=c.Revision
    WHERE r.DesignId IS NULL OR h.OrgId<>c.OrgId OR h.SubjectId<>c.SubjectId OR
      (c.Operation NOT IN ('grant','revoke') AND (r.Operation<>c.Operation OR r.ActorId<>c.ActorId))
  UNION ALL
  SELECT COUNT(*) FROM mkt_cd_receipt c LEFT JOIN mkt_cd_grant g ON g.DesignId=c.DesignId AND g.Revision=c.Revision
    AND g.Recipient=c.Recipient AND g.GrantedBy=c.ActorId
    WHERE c.Operation IN ('grant','revoke') AND g.Recipient IS NULL
  UNION ALL
  SELECT COUNT(*) FROM mkt_cd_grant g LEFT JOIN mkt_cd_receipt c ON g.DesignId=c.DesignId AND g.Revision=c.Revision
    AND g.Recipient=c.Recipient AND g.GrantedBy=c.ActorId AND c.Operation='grant'
    WHERE c.RequestId IS NULL
  UNION ALL
  SELECT COUNT(*) FROM mkt_cd_access a LEFT JOIN mkt_cd_revision r ON r.DesignId=a.DesignId AND r.Revision=a.Revision
    WHERE r.DesignId IS NULL
  UNION ALL
  SELECT COUNT(*) FROM mkt_cd_head h LEFT JOIN mkt_cd_head t ON h.TemplateId=t.Id
    LEFT JOIN mkt_cd_revision r ON r.DesignId=t.Id AND r.Revision=h.TemplateVersion
    WHERE h.Kind<>'template' AND (t.Id IS NULL OR t.OrgId<>h.OrgId OR t.SubjectId<>h.SubjectId OR t.Kind<>'template' OR r.Status<>'approved' OR r.DesignId IS NULL)
  UNION ALL
  SELECT COUNT(*) FROM hwjy_m02_log.base_operation_log WHERE ApiPath LIKE '%campaign-design/%' AND (Params IS NOT NULL OR Result IS NOT NULL)
  UNION ALL
  SELECT ABS(CAST(COUNT(*) AS SIGNED)-CAST((SELECT COUNT(*) FROM mkt_cd_access) AS SIGNED))
    FROM hwjy_m02_log.base_operation_log WHERE ApiPath LIKE '%campaign-design/preview' AND Status=1
  UNION ALL
  SELECT IF(COUNT(*)<(SELECT COUNT(*) FROM mkt_cd_receipt),1,0)
    FROM hwjy_m02_log.base_operation_log WHERE ApiPath LIKE '%campaign-design/%' AND SUBSTRING_INDEX(ApiPath,'/',-1) IN ('edit','review','authorize') AND Status=1
  UNION ALL
  SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name LIKE 'mkt%'
    AND table_name NOT IN ('mkt_cd_head','mkt_cd_grant','mkt_cd_revision','mkt_cd_access','mkt_cd_receipt')
)
SELECT CONCAT('integrity_violations=',SUM(n)) FROM violations;
COMMIT;
