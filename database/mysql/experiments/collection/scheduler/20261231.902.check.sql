SELECT org_id,alias_name,period_sec,COUNT(*) AS active_count FROM int_nd_task
 WHERE kind='periodic' AND state IN ('Queued','Running','Paused','Cancelling')
 GROUP BY org_id,alias_name,period_sec HAVING COUNT(*)>1 OR period_sec NOT BETWEEN 30 AND 86400;
