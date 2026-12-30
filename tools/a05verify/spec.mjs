import { randomUUID } from 'node:crypto'
import { readFileSync } from 'node:fs'
import http from 'node:http'

const { api, tokens, category, month, product } = JSON.parse(readFileSync(0, 'utf8').replace(/^\uFEFF/, ''))
if (!/^http:\/\/127\.0\.0\.1:\d+$/.test(api)) throw new Error('Loopback only')
const auth = {}, prefix = api + '/api/admin/stocktake/'
const ref = 'TEST-REF-01', approval = 'TEST-REF-02'
const key = () => randomUUID()
function check(truth, label) {
  if (!truth) throw new Error('Assertion failed ' + label)
  console.log('PASS ' + label)
}
function same(a,b) { return JSON.stringify(a) === JSON.stringify(b) }
async function request(role, op, body, idempotency=key()) {
  const headers = {'content-type':'application/json'}
  if (role) headers.authorization = tokens[role]
  if (idempotency) headers['Idempotency-Key'] = idempotency
  const response = await fetch(prefix + op, {
    method: body ? 'POST' : 'GET', headers, body: body && JSON.stringify(body),
    redirect:'error',signal:AbortSignal.timeout(15000)
  })
  const payload = await response.json().catch(()=>({}))
  const trace = response.headers.get('x-trace-id')
  const code = /^[a-z0-9_.-]{1,64}$/i.test(payload.code) ? payload.code : '-'
  if (!trace || !/^[a-zA-Z0-9:_-]+$/.test(trace)) throw new Error('Invalid trace header')
  console.log('HTTP ' + [op,response.status,code,trace].join(' '))
  if (JSON.stringify(payload).includes('PRIVATE-TEST')) throw new Error('Unsafe echo')
  return { status:response.status, success:payload.success, data:payload.data, code, trace }
}
async function ok(role,op,body,k) {
  const res=await request(role,op,body,k)
  if (!res.success || !res.data) throw new Error(op+' failed '+res.status+' '+res.code)
  return res.data
}
async function denied(role,op,body,expected,k) {
  const r=await request(role,op,body,k)
  check(!r.success && (typeof expected === 'number' ? r.status===expected : r.code===expected),op+' refused '+expected)
}
const plan=(warehouse='W01',change={})=>({
  cycle:'first',category,period:'2026-'+month,scopeVersion:'V1',warehouse,bin:'B01',
  productCode:product,batchId:'OLD-01',cutoff:'2026-'+month+'-20T23:59:59+08:00',evidenceRef:ref,...change
})
const create=(p,role='owner',k)=>ok(role,'create',{expectedOrgId:auth[role],plan:p},k)
const batch=(quantity,unit='瓶')=>({mode:'batch',quantity,unit})
const scan=(code,unit='瓶')=>({mode:'code',quantity:1,unit,code})
const stamp=(r,role='owner')=>({expectedOrgId:auth[role],id:r.id,version:r.version})
const detail=(r,role='owner')=>ok(role,'detail',{expectedOrgId:auth[role],id:r.id})
const report=(r,lines,extra={})=>({...stamp(r),lines,evidenceRef:ref,reason:'复点',...extra})
const decide=(r,decision)=>({...stamp(r),decision,reason:'复点',evidenceRef:approval})
const review=(r,decision='finance',role='finance')=>ok(role,'review',decide(r,decision))
const pass=async r=>review(await review(r),'approve','region')
const precheck=r=>ok('region','precheck',stamp(r))
const page=(role,status)=>ok(role,'page',{expectedOrgId:auth[role],page:1,size:100,status})
const delay=ms=>new Promise(resolve=>setTimeout(resolve,ms))
async function loseResponse(op,role,body,idempotency) {
  await new Promise((resolve,reject)=>{
    const req=http.request(prefix+op,{method:'POST',headers:{'content-type':'application/json',
      'Idempotency-Key':idempotency,authorization:tokens[role]}},res=>{
      // Simulate a client deadline between server commit and reading the response body.
      if(res.statusCode!==200) return reject(new Error('Unexpected simulated timeout status '+res.statusCode))
      res.destroy()
      resolve()
    })
    req.once('error',reject)
    req.end(JSON.stringify(body))
  })
}

await denied('','scope',undefined,401)
for(const role of Object.keys(tokens)) {
  if(role==='expired') { await denied(role,'scope',undefined,'ST.Expired'); continue }
  const scope=await ok(role,'scope')
  if(scope.duty!==role || typeof scope.orgId!=='string')throw new Error('Identity mismatch')
  auth[role]=scope.orgId
}
check(auth.owner!==auth.other && auth.owner===auth.delegate,'server derived organizations and responsibilities')
await denied('owner','page',{expectedOrgId:auth.other},'ST.Scope')
await denied('delegate','create',{expectedOrgId:auth.owner,plan:plan()},403)
await denied('owner','create',{expectedOrgId:auth.owner,plan:plan()},'ST.Key',null)
const k1=key(), p=plan(), a=await create(p,'owner',k1)
check(typeof a.id==='string' && a.status==='unreported' && same(a,await create(p,'owner',k1)),'replayed create returns original string id')
await denied('owner','create',{expectedOrgId:auth.owner,plan:plan('W02')},'ST.Conflict',k1)
await denied('owner','create',{expectedOrgId:auth.owner,plan:p},'ST.Duplicate')
await denied('owner','create',{expectedOrgId:auth.owner,plan:plan('W03',{cutoff:p.cutoff.replace('23:59','22:59')})},'ST.Authority')
const b=await create(p,'other')
const original=await detail(a), other=await detail(b,'other')
check(original.task.snapshot.productId!==other.task.snapshot.productId && other.task.plan.productCode===p.productCode,'same product code isolated by subject')
await denied('other','detail',{expectedOrgId:auth.other,id:a.id},'ST.Missing')
await denied('other','report',{...report(a,[batch(10)]),expectedOrgId:auth.other},'ST.Missing')
await denied('warehouse','detail',{expectedOrgId:auth.owner,id:a.id},'ST.Missing')
check(!(await page('other')).items.some(x=>x.id===a.id),'list and detail isolate subjects')
const pre=await precheck(a), blank=await detail(a)
check(!blank.history.at(-1).check.eligible && blank.task.count==null,'unreported blocked precheck, never zero')
check(same(pre,await precheck(pre)),'repeated blocked check produces no second batch')
await denied('owner','report',report(pre,[{mode:'batch',unit:'瓶'}]),'P0.Validation')
await denied('owner','report',report(pre,[scan('BOX-01','箱'),scan('BOT-01')]),'ST.DUPLICATE_ITEM')
await denied('owner','report',report(pre,[scan('PRIVATE-TEST')]),'ST.UNRECOGNIZED')
await denied('owner','report',report(pre,[scan('CONFLICT-01')]),'ST.CODE_CONFLICT')
const initial=report(pre,[batch(16,'箱'),{mode:'uncoded',quantity:4,unit:'瓶'}])
const k2=key()
await loseResponse('report','delegate',initial,k2)
const r=await ok('delegate','report',initial,k2)
check(r.version===pre.version+1 && (await detail(a)).history.length===r.version,'lost response then replay created one real report')
await denied('delegate','report',{...initial,reason:'漏盘'},'ST.Conflict',k2)
await denied('delegate','report',{...initial,version:r.version},'ST.Repeat')
await denied('owner','review',decide(r,'finance'),'ST.Self')
await denied('finance','review',decide(r,'approve'),'ST.Review')
await denied('owner','report',report(r,[scan('BOT-01'),batch(100)],{relabel:true}), 'ST.RELABEL_TOTAL')
const add=report(r,[scan('BOT-01'),batch(99)],{relabel:true,reason:'补码'})
const [m1,m2]=await (async()=>{const guid=key();return Promise.all([ok('sales','report',add,guid),ok('sales','report',add,guid)])})()
check(same(m1,m2) && (await detail(a)).task.count.total===100,'concurrent identical relabel, total remains 100')
const concurrent=await Promise.all([1,2].map(()=>request('finance','review',decide(m1,'finance'))))
check(concurrent.filter(x=>x.success).length===1 && concurrent.some(x=>x.code==='ST.Stale'),'concurrent finance review one winner')
const final=await review(concurrent.find(x=>x.success).data,'approve','region')
const opening=await precheck(final), twice=await precheck(opening)
await denied('owner','report',report(twice,[scan('BOT-01'),batch(99)]),'ST.Frozen')
const frozen=await detail(a), t=frozen.task
check(same(opening,twice) && t.approved===100 && t.comparison.eligible && t.comparison.afterCutoff===99 &&
  t.snapshot.book===100 && t.snapshot.shipped===1 && t.snapshot.etsCodes===108 && t.snapshot.etsComparable===100 &&
  t.count.coded===1 && frozen.history.length===opening.version,'cutoff 100 +0 -1 =99, 108 raw ETS codes normalize to 100, approved once')
console.log('BALANCE cutoff=100 received=0 shipped=1 later=99 approved=100 coded=1 handoff=100 postings=0')
const rebound=await create(plan('W03'))
await denied('delegate','report',report(rebound,[scan('BOT-01')]),'ST.Duplicate')
check((await detail(rebound)).history.length===1 && (await detail(rebound)).task.count==null,'DB unique collision after UPDATE rolls back count and history')
const zero=await ok('owner','report',report(rebound,[batch(0)]))
const approvedZero=await pass(zero)
check((await detail(approvedZero)).task.approved===0 && (await page('owner','zero')).items.some(x=>x.id===rebound.id),'explicit zero separately searchable')
const todo=await create(plan('W02'))
const missed=await ok('owner','report',report(todo,[batch(16)],{reason:'',evidenceRef:'',photoRef:'TEST-PHOTO-01'}))
check(missed.status==='returned' && (await detail(await precheck(missed))).task.comparison.eligible===false,'missing evidence and unapproved difference blocked')
const corrected=await ok('owner','report',report((await detail(todo)).task,[batch(16)]))
const back=await review(await review(corrected),'return','region')
const confirm=await pass(await ok('delegate','report',report(back,[batch(15)])))
const delta=await detail(confirm)
check(delta.task.approved===15 && delta.task.count.difference===-2 && delta.history.filter(h=>h.action==='report').length===3,'independent return and correction preserve original quantity and evidence')
for (const w of ['W04','W05','W06','W07','W08','W09','W10','W11']) {
  const guid = key()
  const row= w==='W04' ? await Promise.all([create(plan(w),'owner',guid),create(plan(w),'owner',guid)]).then(([a,b])=>{
    check(same(a,b),'concurrent same-key create without authority returns a single original receipt')
    return a
  }) : await create(plan(w))
  const reportResult=await ok('owner','report',report(row,[batch(100)]))
  if (['W04','W07','W09'].includes(w)) await denied('finance','review',decide(reportResult,'finance'),'ST.Pending')
  const candidate=['W04','W07','W09'].includes(w)?reportResult:await pass(reportResult)
  const before=await detail(await precheck(candidate))
  check(!before.history.at(-1).check.eligible && before.task.comparison.errors.length>0,w+' unresolved source blocks adoption')
}
const newPack=await create(plan('W01',{batchId:'NEW-01'}))
const newer=await detail(await ok('owner','report',report(newPack,[batch(1,'箱')])))
check(newer.task.count.total===12,'new packaging 12 bottles')
const noRule=await create(plan('W01',{batchId:'NO-RULE'}))
await denied('owner','report',report(noRule,[batch(1,'箱')]),'ST.UNIT_RULE')
const outside=await create(plan('W01',{bin:'B02'}))
const month2=month==='12'?'11':'12'
const alternative={period:'2026-'+month2,cutoff:'2026-'+month2+'-20T23:59:59+08:00'}
const dupe=await create(plan('W01',alternative))
check((await detail(outside)).task.coverage==='outside' && (await detail(dupe)).task.coverage==='duplicate','coverage includes duplicate and outside without adoption')
await denied('owner','create',{expectedOrgId:auth.owner,plan:p},'ST.Duplicate')
const factory=await create(plan('W02',{category:'finished',cycle:'month'}))
await denied('sales','detail',{expectedOrgId:auth.owner,id:factory.id},'ST.Missing')
const routine=await pass(await ok('warehouse','report',report(factory,[batch(16)])))
await denied('region','precheck',stamp(routine),'ST.Cycle')
const quarter=await create(plan('W02',{...alternative,category:'finished',cycle:'quarter'}))
const quarterResult=await pass(await ok('warehouse','report',report(quarter,[batch(17)])))
const rerun=await pass(await ok('warehouse','report',report(routine,[batch(15)])))
const updated=await detail(rerun)
check(updated.task.approved===15 && updated.task.comparison.afterCutoff===21 &&
  !updated.task.comparison.eligible && (await detail(quarterResult)).task.approved===17 &&
  updated.history.filter(h=>h.action==='approve').length===2,'prior period correction preserves later period, book17+4=21; handoff only')
const scopeRows=await page('owner')
check(['missing','included','pending','duplicate','outside','zero'].every(k=>scopeRows.coverage[k]>0),'all roster categories and reported zero represented')
// A01-INT-01. Keep the client's version and idempotency key separate from the
// business requirement carried by a returned correction.
const first = await create(plan('W01', { category:'wip' }))
const v2 = await ok('owner','report',report(first,[batch(99)]))
const wrong = report(v2,[batch(100)],{reason:''})
const firstKey = key()
const v3 = await ok('owner','report',wrong,firstKey)
check(v2.status==='accepted' && v3.status==='returned' && same(v3,await ok('owner','report',wrong,firstKey)),
  'book 100 then 99 with reason, 100 without reason returns, same key replays')
await denied('owner','report',{...wrong,reason:'复点'},'ST.Conflict',firstKey)
const beforeRetry = await detail(v3)
const nextKey = key(), retry = {...wrong,version:v3.version}
const repeat = await Promise.all([1,2].map(()=>ok('owner','report',retry,nextKey)))
const v4 = repeat[0], afterRetry = await detail(v4)
check(same(v4,repeat[1]) && v4.version===4 && v4.status==='returned' &&
  afterRetry.task.count.isCorrection && afterRetry.task.count.alerts.includes('待补差异或补正原因') &&
  same(beforeRetry.history,afterRetry.history.slice(0,3)), 'new key with latest version still requires correction, one concurrent write')
await denied('finance','review',decide(v4,'finance'),'ST.Review')
const amended = report(v4,[batch(100)])
const race = await Promise.all([1,2].map(()=>request('owner','report',amended)))
check(race.filter(x=>x.success).length===1 && race.some(x=>x.code==='ST.Stale'),'one correct submission wins among distinct keys')
const v5 = race.find(x=>x.success).data
await denied('owner','review',decide(v5,'finance'),'ST.Self')
const resolved = await detail(await precheck(await pass(v5)))
check(resolved.task.approved===100 && resolved.task.version===8 && resolved.task.comparison.afterCutoff===99 &&
  resolved.history.length===8 && same(afterRetry.history,resolved.history.slice(0,4)) &&
  resolved.history[5].duty==='finance' && resolved.history[6].duty==='region' &&
  resolved.history[7].check.eligible, 'independent corrected finance review, approval and precheck preserve original history')
console.log('PASS completed Stocktake API')

