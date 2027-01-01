SELECT r.job,r.expected,count(m.id) AS governed,sum(m.status='Adopted') AS adopted,
 sum(m.status='Pending') AS pending,sum(m.status='Review') AS reviewing,
 sum(m.status='Rejected') AS rejected,sum(m.status='Archived') AS archived,
 sum(m.status='Adopted' AND (p.Id IS NULL OR u.Id IS NULL)) AS broken
 FROM mdm_nd_run r JOIN mdm_nd_mapping m ON m.job=r.job AND m.org=r.org
 LEFT JOIN pub_catalog_item p ON p.Id=m.item AND p.OrgId=m.org AND p.Kind='product' AND p.Enabled AND NOT p.IsDeleted
 LEFT JOIN pub_catalog_item u ON u.Id=p.UnitId AND u.OrgId=m.org AND u.Kind='unit' AND u.Enabled AND NOT u.IsDeleted
 GROUP BY r.job,r.expected;
SELECT status,count(*) FROM pub_outbox WHERE event_type='NdProductPublished' GROUP BY status;
SELECT count(*) FROM pub_inbox WHERE event_type='NdProductPublished';
