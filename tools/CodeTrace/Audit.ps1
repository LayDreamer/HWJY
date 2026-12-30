# Use only through Lab.ps1 Audit, with application stopped.
Assert-Quiescent
$summary=Invoke-LabSql @"
USE ct_main;
SELECT CONCAT('cases=',COUNT(*),' versions=',SUM(version_no),' held=',SUM(held)) FROM mkt_ct_case;
SELECT CONCAT('events=',COUNT(*),' distinctReceipts=',COUNT(DISTINCT receipt_id)) FROM mkt_ct_event;
SELECT CONCAT('requestKeys=',COUNT(*),' completed=',COUNT(case_id)) FROM mkt_ct_receipt;
SELECT CONCAT('log route=',SUBSTRING_INDEX(ApiPath,'/',-1),' rows=',COUNT(*),' ok=',SUM(Status+0),' storedBodies=',SUM(Params IS NOT NULL OR Result IS NOT NULL))
 FROM ct_log.base_operation_log WHERE ApiPath LIKE 'api/admin/code-trace/%' GROUP BY ApiPath ORDER BY ApiPath;
SELECT CONCAT('case=',c.id,' v',e.version_no,' ',e.action,' ',e.state,' ',e.mapping_status,' ',e.recheck_status,' ',e.correction_status,' actor=',DENSE_RANK() OVER (PARTITION BY e.case_id ORDER BY e.actor_id),' approved=',IF(e.conclusion='','-',e.conclusion),' appeal=',e.appeal_id<>'',' receiptLinks=',(SELECT COUNT(*) FROM mkt_ct_receipt r WHERE r.case_id=c.id AND r.version_no=e.version_no),' atUTC=',e.at_utc)
 FROM mkt_ct_event e JOIN mkt_ct_case c ON e.case_id=c.id ORDER BY e.case_id,e.version_no;
SET SESSION group_concat_max_len=1000000;
SELECT CONCAT('ledgerSHA256=',SHA2(GROUP_CONCAT(CONCAT_WS('/',case_id,version_no,actor_id,action,receipt_id,at_utc,evidence_ref,decision,conclusion,state,appeal_id,mapping_version,product_id,relation_version,mapping_status,recheck_status,correction_status) ORDER BY case_id,version_no),256)) FROM mkt_ct_event;
SELECT CONCAT('headSHA256=',SHA2(GROUP_CONCAT(CONCAT_WS('/',id,subject_id,org_id,business_key,version_no,state,updated_at,adopted,held) ORDER BY id),256)) FROM mkt_ct_case;
SELECT CONCAT('receiptSHA256=',SHA2(GROUP_CONCAT(CONCAT_WS('/',actor_id,request_key,digest,case_id,version_no) ORDER BY actor_id,request_key),256)) FROM mkt_ct_receipt;
"@
$summary
$bad=Invoke-LabSql @"
USE ct_main;
SELECT COUNT(*) FROM mkt_ct_case c WHERE version_no<>(SELECT COUNT(*) FROM mkt_ct_event e WHERE e.case_id=c.id)
 OR NOT EXISTS(SELECT 1 FROM mkt_ct_event e WHERE e.case_id=c.id AND e.version_no=c.version_no AND e.state=c.state);
SELECT COUNT(*) FROM mkt_ct_event e WHERE NOT EXISTS(SELECT 1 FROM mkt_ct_receipt r WHERE r.case_id=e.case_id AND r.version_no=e.version_no AND r.action=e.action AND r.actor_id=e.actor_id);
SELECT COUNT(*) FROM mkt_ct_receipt WHERE case_id IS NULL OR version_no IS NULL;
SELECT COUNT(*) FROM mkt_ct_event e JOIN mkt_ct_event x ON x.case_id=e.case_id AND x.version_no<e.version_no AND x.appeal_id=e.appeal_id AND x.actor_id=e.actor_id
 WHERE e.action IN ('return','review') AND x.action IN ('open','supplement','submit','appeal');
SELECT COUNT(*) FROM ct_log.base_operation_log WHERE ApiPath LIKE 'api/admin/code-trace/%' AND (Params IS NOT NULL OR Result IS NOT NULL OR ApiMethod<>'post');
SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='ct_main' AND table_name REGEXP 'stock|award|inventory|entitlement|balance|prize';
SELECT COUNT(*) FROM information_schema.table_privileges WHERE table_schema='ct_main' AND GRANTEE=CONCAT(QUOTE('ct_app'),'@',QUOTE('%')) AND PRIVILEGE_TYPE IN ('INSERT','UPDATE','DELETE') AND table_name NOT IN('base_user','mkt_ct_case','mkt_ct_receipt','mkt_ct_event');
SELECT COUNT(*) FROM information_schema.table_privileges WHERE table_schema='ct_main' AND table_name='mkt_ct_event' AND GRANTEE=CONCAT(QUOTE('ct_app'),'@',QUOTE('%')) AND PRIVILEGE_TYPE IN ('UPDATE','DELETE');
SELECT IF(COUNT(*)=1,0,1) FROM mkt_ct_case WHERE code_id='A-Fix' AND subject_id='A' AND version_no=11 AND adopted AND held;
SELECT IF(COUNT(DISTINCT ApiPath)=6,0,1) FROM ct_log.base_operation_log WHERE ApiPath LIKE 'api/admin/code-trace/%';
"@
if($bad.Count -ne 10 -or ($bad | Where-Object {$_ -ne '0'})){throw 'Reconciliation failed'}
Write-Host '10/10 reconciliation checks passed'
