// Verify current API, per-revision evidence and receipts, plus the independent platform log channel.
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict')
const evidence=path.resolve(__dirname,'../../../evidence')
const read=n=>JSON.parse(fs.readFileSync(path.join(evidence,n+'.json')))
const query=`
SELECT 'line',l.subject_id,l.source_instance,l.source_key,l.revision,l.state,IFNULL(l.reason,'-'),
  IFNULL(l.original->>'$.Quantity','null'),l.current_result->>'$.Result.StandardQuantity',
  l.current_result->>'$.Result.ProductId',l.current_result->>'$.Result.UnitRuleVersion',
  l.current_result->>'$.Result.MappingVersion',l.original->>'$.EvidenceRef',
  (SELECT COUNT(*) FROM std_ur_event e WHERE e.line_id=l.id),
  (SELECT COUNT(*) FROM std_ur_event e WHERE e.line_id=l.id AND e.revision=l.revision AND e.after_result=l.current_result)
FROM std_ur_line l ORDER BY l.subject_id,l.source_instance,l.source_key;
SELECT 'event',l.subject_id,l.source_instance,l.source_key,e.revision,e.action_name,
  e.after_result->>'$.Status',IFNULL(e.decision,'-'),IFNULL(e.evidence_ref,'-'),
  c.action_name=e.action_name AND (c.line_id=l.id OR (e.action_name='import' AND c.line_id IS NULL))
    AND c.receipt->>'$.Version'=e.revision,
  IF(e.revision=1,e.before_result IS NULL,e.before_result=prior.after_result),
  IF(e.action_name='review',e.actor<>prior.actor,1),
  (SELECT COUNT(*) FROM hwjy_a04_log.base_operation_log op
    WHERE op.CreatedUserId=e.actor AND op.ApiPath LIKE CONCAT('%/unit-review/',e.action_name)
    AND op.Status=1 AND op.Params IS NULL AND op.Result IS NULL AND op.Msg LIKE '%trace=%')
FROM std_ur_event e JOIN std_ur_line l ON l.id=e.line_id
LEFT JOIN std_ur_event prior ON prior.line_id=e.line_id AND prior.revision=e.revision-1
LEFT JOIN std_ur_command c ON l.org_id=c.org_id AND l.subject_id=c.subject_id AND c.request_key=e.request_key AND c.actor=e.actor
ORDER BY l.subject_id,l.source_instance,l.source_key,e.revision;
SELECT 'command',action_name,COUNT(*),SUM(receipt->>'$.Affected') FROM std_ur_command GROUP BY action_name ORDER BY action_name;
SELECT 'platform',SUBSTRING_INDEX(ApiPath,'/',-1),COUNT(*),SUM(Status+0),SUM(Params IS NOT NULL OR Result IS NOT NULL),SUM(Msg LIKE '%trace=%')
FROM hwjy_a04_log.base_operation_log WHERE ApiPath LIKE '%/unit-review/%' GROUP BY ApiPath ORDER BY ApiPath;
SELECT 'other',(SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema=DATABASE()),
 (SELECT COUNT(*) FROM std_ur_scope WHERE enabled=1),
 (SELECT COUNT(*) FROM p0_schema_migration WHERE Version='20261229.403' AND Status='Succeeded');
`
const r=require('node:child_process').spawnSync('pwsh',['-NoProfile','-File','tools/a04-lab/Lab.ps1','-Action','Sql'],{encoding:'utf8',input:query,windowsHide:true})
assert.equal(r.status,0)
const rows=r.stdout.trim().split(/\r?\n/).map(x=>x.split('\t'))
const lines=rows.filter(x=>x[0]==='line'),events=rows.filter(x=>x[0]==='event'),commands=rows.filter(x=>x[0]==='command'),logs=rows.filter(x=>x[0]==='platform')
console.log('lines',lines.length,'events',events.length,'command actions',commands.length,'platform routes',logs.length)
assert.equal(lines.length,30);assert.equal(events.length,40)
assert.equal(commands.reduce((s,x)=>s+Number(x[3]),0),events.length)
assert.ok(events.every(x=>x[9]==='1'&&x[10]==='1'&&x[11]==='1'&&Number(x[12])>0))
assert.ok(lines.every(x=>x[4]===x[13] && x[14]==='1'))
assert.deepEqual(rows.at(-1),['other','0','8','1'])
assert.equal(logs.length,10);assert.ok(logs.every(x=>x[4]==='0'&&x[5]===x[2]))
const board=read('stable')
for(const row of board.items){
  const item=lines.find(x=>x[1]===row.subjectId && x[2]===row.sourceInstance && x[3]===row.sourceKey)
  assert.deepEqual(item.slice(4,13),[row.version,row.status,row.reason||'-',row.quantity,row.standardQuantity,row.productId,row.unitRuleVersion,row.mappingVersion,row.evidenceRef].map(String))
}
for(const name of ['history','disposition']){
  const {row,history}=read(name)
  for(const v of history){
    const ev=events.find(x=>x[1]===row.subjectId && x[2]===row.sourceInstance && x[3]===row.sourceKey && +x[4]===v.version)
    assert.deepEqual(ev.slice(5,9),[v.action,v.after.status,v.decision||'-',v.evidenceRef||'-'])
  }
}
const before=read('before')
for(const x of lines.filter(x=>x[1]==='402')){
  const original=before.items.find(v=>v.sourceInstance===x[2]&&v.sourceKey===x[3])
  assert.deepEqual(x.slice(4,9),['1',original.status,original.reason||'-',original.quantity,String(original.standardQuantity)])
}
const hash=require('node:crypto').createHash('sha256').update(JSON.stringify({lines,events:events.map(e=>e.slice(0,12)),commands})).digest('hex')
const dest=process.argv[2]==='resume'?'restarted':'baseline-db'
if(dest==='restarted')assert.equal(hash,read('baseline-db').hash)
fs.writeFileSync(path.join(evidence,dest+'.json'),JSON.stringify({hash,lines,events,commands,logs},null,2))
console.log('PASS line snapshots, event continuity, actors, receipts, route logs, hashes',hash)

