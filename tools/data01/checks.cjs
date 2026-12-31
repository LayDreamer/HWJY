const assert=require('node:assert/strict')
const {randomUUID}=require('node:crypto')
module.exports=async({root,env,sql,wait,publish,adjustments})=>{
 let count=0
 const call=async(path,data,role='maker',expected=200,key=randomUUID())=>{
  let r=await fetch(root+'/api/data01/v1/'+path,{method:'POST',headers:{Authorization:'Bearer '+env['D01_'+role],'Content-Type':'application/json','Idempotency-Key':key},body:JSON.stringify(data)})
  let result=await r.json()
  count++
  assert.equal(r.status,expected,[path,data.action||data.view,role,result.code,result.traceId].join(' '))
  return result.data||result.code
 }
 const query=(view,fields={},role)=>call('query',{view,...fields},role)
 const change=(action,id,role='maker',expected=200,extra={})=>call('command',{action,id,evidence:'EV-1',...extra},role,expected)
 const submit=async rules=>(await change('Submit','','maker',200,{rules})).ids
 const approve=id=>change('Approve',id,'checker')
 const processBatch=async(batch,fault=false)=>{
   let {revision}=await call('replay/'+batch,{})
   for(let i=0;i<230;i++){
    let job=(await query('jobs',{batch:String(batch)})).items[0]
    if(job?.revision===revision&&job.state==='Done')return job
    if(job?.state==='Running'&&fault&&sql("SELECT COUNT(*) FROM data01_main.std_projection_applied WHERE scope_version_id=1")==='1'){
     sql("UPDATE data01_ods.int_projection_work SET lease_until=UTC_TIMESTAMP(6)-INTERVAL 1 SECOND WHERE scope_version_id=1 AND state='Running'")
     fault=false
    }
    await wait(150)
   }
   throw Error('timeout batch '+batch)
 }
 const rule={kind:'Object',objectType:'Product',name:'示例商品',target:'STD01',basis:'AB01',source:'Nanda',instance:'S1',from:'2024-01-01T00:00:00Z',until:'2030-01-01T00:00:00Z'}
 const mapping={...rule,kind:'Mapping',key:'P01',code:'A01',spec:'500ml'}
 const unit={...rule,kind:'Unit',spec:'500ml',unit:'箱',code:'瓶',numerator:6,denominator:1}
 const boundary='2026-01-01T00:00:00Z'
 assert.equal((await query('batches')).total,48)
 for(let [batch,code] of [[3,'Unpublished'],[4,'Incomplete']])assert.equal(await call('replay/'+batch,{},'maker',409),code)
 let job=await processBatch(1,true)
 assert.equal(job.attempt_no,'2')
 let issues=await query('issues')
 assert.equal(issues.total,3)
 assert(issues.items.every(x=>x.reason_code==='MissingMapping'))
 console.log('publish barrier, confirmation loss, G1 reclaim, missing mappings PASS')
 let first=issues.items[0]
 await change('Investigate',first.id)
 await change('Evidence',first.id)
 await change('Close',first.id,'checker',409)
 const key=randomUUID(),payload={action:'Submit',id:'',evidence:'EV-R',rules:[rule]}
 let r=await call('command',payload,'maker',200,key)
 assert.deepEqual(await call('command',payload,'maker',200,key),r)
 assert.equal(await call('command',{...payload,evidence:'EV-X'},'maker',409,key),'RequestConflict')
 await approve(r.ids[0])
 const [mappingId,duplicate,old,newer,field,money]=await submit([mapping,mapping,{...unit,until:boundary},{...unit,numerator:12,from:boundary},
 {...rule,kind:'Field',field:'state',target:'status',conversion:'Enum',dictionary:{S:'Sold'}},
 {...rule,kind:'Field',field:'amount',target:'amt',conversion:'Money'}])
 await change('Approve',mappingId,'maker',403)
 await call('fixture/revoke',{})
 await change('Approve',mappingId,'second',403)
 const results=await Promise.all([mappingId,duplicate].map(id=>fetch(root+'/api/data01/v1/command',{method:'POST',headers:{Authorization:'Bearer '+env.D01_checker,'Content-Type':'application/json','Idempotency-Key':randomUUID()},body:JSON.stringify({action:'Approve',id,evidence:'EV-C'})}).then(async r=>[id,r.status,(await r.json()).code])))
 assert.deepEqual(results.map(x=>x[1]).sort(),[200,409])
 const loser=results.find(x=>x[1]===409)
 assert.equal(loser[2],'Overlap')
 await change('Return',loser[0],'checker')
 for(let id of [old,newer,field,money])await approve(id)
 for(let bad of [{...unit,denominator:0},{...unit,denominator:7},{...mapping,until:rule.from}])await change('Submit','','maker',409,{rules:[bad]})
 console.log('idempotency, conflict, four eyes, concurrent approval, revoke, denominator, interval PASS')
 await processBatch(1)
 await processBatch(1)
 let facts=await query('facts',{batch:'1'})
 console.log('A04',facts.items.map(x=>[x.row_key,x.reason,x.output_line.quantity]))
 assert.deepEqual(facts.items.map(x=>x.output_line.quantity),[-12,24,12])
 assert.equal(facts.items[2].output_line.fields.status,'Sold')
 assert.equal((await query('history',{batch:'1'})).total,6)
 assert.equal((await query('issues')).total,3)
 await change('Retest',first.id)
 await change('Close',first.id,'checker')
 await change('Reopen',first.id)
 await processBatch(2)
 assert.equal((await query('trace',{key:'L01'})).total,3)
 assert.equal((await query('trace',{key:'L01',batch:'2'})).items[0].output_line.quantity,18)
 assert.equal((await query('resolve',{source:'Nanda',instance:'S1',objectType:'Product',key:'P01',at:boundary})).total,1)
 assert.equal((await query('mappings',{target:'STD01',state:'Approved'})).total,1)
 for(let role of ['outside','other']){
  assert.equal((await query('facts',{id:facts.items[0].id},role)).total,0)
  assert.equal((await call('export',{view:'facts'},role)).total,0)
  assert.equal((await query('audit',{},role)).total,0)
  await call('replay/1',{},role,409)
  await change('Investigate',first.id,role,409)
  let id=(await change('Submit','',role,200,{rules:[mapping]})).ids[0]
  assert.equal((await query('mappings',{id},'maker')).total,0)
 }
 await call('export',{view:'facts'},'limited',403)
 assert.deepEqual((await call('export',{view:'facts',batch:'1'})).items,facts.items)
 await processBatch(5)
 let errors=await query('facts',{batch:'5'})
 console.log('quality',errors.items.map(x=>x.reason))
 assert.equal(errors.total,12)
 assert(errors.items.every(x=>x.reason))
 let check=(await change('Check','5')).ids[0]
 await change('Review',check,'checker')
 let c=(await query('checks',{id:check})).items[0]
 assert.equal(c.summary.exceptions,12)
 assert.equal(c.summary.duplicates,2)
 console.log('history, corrections, inverse trace, restricted export, review, issue lifecycle PASS')
 for(let [i,source] of ['ETS','NC','EAS','OA'].entries()){
   await approve((await submit([{...mapping,source}]))[0])
   await processBatch(10+i)
   assert.equal((await query('facts',{source})).items[0].output_line.quantity,12)
 }
 let start=Date.now()
 const batchIds=await submit(Array.from({length:100},(_,i)=>({...mapping,key:'IMPORT'+i})))
 assert.equal(batchIds.length,100)
 console.log('100 pending mappings ms',Date.now()-start)
 start=Date.now()
 await processBatch(20)
 console.log('1000 rows processing ms',Date.now()-start)
 start=Date.now()
 let id=(await change('Check','20')).ids[0]
 let report=(await query('checks',{id})).items[0].summary
 console.log('reconciliation ms',Date.now()-start,report)
 assert.equal(report.valid,1000)
 assert.equal(report.documents,500)
 assert.equal(report.targets,1)
 start=Date.now()
 for(let p=1;p<=10;p++)assert.equal((await query('facts',{batch:'20',page:p,size:100})).items.length,100)
 console.log('10 pages x100 ms',Date.now()-start)
 for(let i=100;i<140;i++)await call('replay/'+i,{})
 for(let i=0;i<200&&sql("SELECT COUNT(*) FROM data01_ods.int_projection_work WHERE scope_version_id>=100 AND state='Done'")!=='40';i++)await wait(200)
 assert.equal(sql('SELECT COUNT(*) FROM data01_main.std_d01_fact WHERE batch>=100'),'40')
 await change('Rebuild','1')
 await processBatch(1)
 const rebuilt=(await change('Check','1')).ids[0]
 const {delta}=(await query('checks',{id:rebuilt})).items[0].summary
 assert.equal(delta.compared,3)
 assert.equal(delta.changed,0)
 const oid=(await submit([{...rule,target:'STD02'}]))[0]
 await approve(oid)
 assert.equal((await query('duplicates')).total,2)
 const mid=(await submit([{...rule,kind:'Merge',target:'STD01',key:'STD02'}]))[0]
 await approve(mid)
 assert.equal((await query('suggest',{objectType:'Product',code:'A01',at:boundary})).total,5)
 const keyQuery={source:'Nanda',instance:'S1',objectType:'Product',key:'P01'}
 const prior=(await query('resolve',{...keyQuery,at:boundary})).items[0]
 const cut='2029-01-01T00:00:00Z'
 await change('Expire',prior.id,'checker',200,{at:cut})
 assert.equal((await query('resolve',{...keyQuery,at:cut})).total,0)
 await approve((await submit([{...mapping,target:'STD02',from:cut}]))[0])
 assert.equal((await query('resolve',{...keyQuery,at:cut})).items[0].target,'STD02')
 assert.equal((await query('resolve',{...keyQuery,at:boundary})).items[0].target,'STD01')
 console.log('rebuild unchanged, candidate, duplicate names, expiry and remap PASS')
 publish()
 await call('capture/9001',{},'outside',403)
 const load=async()=>{
   const {revision}=await call('capture/9001',{})
   for(let i=0;i<120;i++){
     const job=(await query('jobs',{batch:'9001'})).items[0]
     if(job?.state==='Done'&&job.revision===revision)return (await query('facts',{batch:'9001'})).items
     await wait(150)
   }
   throw Error('publication timeout')
 }
 const missing=await load()
 assert.equal(missing.length,2)
 assert(missing.every(f=>f.reason==='MissingMapping'))
 const product={...rule,instance:'S2',target:'SKU18',name:'商品18'}
 await approve((await submit([product]))[0])
 for(const x of await submit([{...mapping,instance:'S2',target:'SKU18',key:'18',code:'00018'},{...unit,target:'SKU18'}]))await approve(x)
 const projected=await load()
 assert.equal(projected.find(f=>f.standard_id==='SKU18').output_line.quantity,12)
 assert.equal(projected.filter(f=>f.reason==='MissingMapping').length,1)
 assert.deepEqual(await load(),projected)
 console.log('G1 real publication -> D01 missing 2 -> approved SKU18, historical quantity 12, unmatched 1, idempotent replay')
 adjustments()
 const withdrawn=(await submit([mapping]))[0]
 await change('Withdraw',withdrawn,'checker',403)
 await change('Withdraw',withdrawn)
 await change('Approve',withdrawn,'checker',409)
 await processBatch(6)
 const overflow=(await query('facts',{batch:'6'})).items
 assert.equal(overflow.filter(x=>x.reason==='InvalidAdjustment' && x.output_line.quantity===null).length,2)
 await processBatch(7)
 const balanced=(await query('facts',{batch:'7'})).items
 assert.deepEqual(balanced.map(x=>x.output_line.quantity).sort((a,b)=>a-b),[-12,-12,24])
 console.log('Data02 withdrawn rule cannot activate; 24-12-18 pending, 24-12-12 accepted')
 console.log('40 Nanda structure labels, five source adapters PASS requests',count)
}
