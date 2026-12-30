import { readFileSync, writeFileSync } from 'node:fs'
import { randomUUID } from 'node:crypto'
import { deepStrictEqual } from 'node:assert'

const auth = JSON.parse(readFileSync(0, 'utf8').replace(/^\uFEFF/, ''))
const at = '2026-10-31T23:59:59+08:00'
const seen = '2026-11-01T00:00:00Z'
const stock = '/api/admin/stocktake/'
const trace = '/api/admin/code-trace/'
const unit = '/api/admin/unit-review/'
const manifest = '../Evidence/joint-read.json'
const evidence = '../Evidence/joint-public.json'
const batches = ['OLD-01','NEW-01']
// MySQL JSON may normalize 2.0000 to 2.0. Compare exact integer ten-thousandths, never binary floats.
function exact(text, expected) {
  if (typeof text !== 'string' || !/^\d{1,14}(\.\d{1,4})?$/.test(text)) return false
  const [whole, fraction = ''] = text.split('.')
  return BigInt(whole + fraction.padEnd(4,'0')) === BigInt(expected) * 10000n
}
const number = i => String(i).padStart(2, '0')
let step = 'begin', calls = 0, traces = new Set()
function check(label, condition) {
  step = label
  if (!condition) throw Error('Assertion failed')
  console.log('PASS', label)
}
function equal(a,b) { deepStrictEqual(a,b) }
async function call(root, role, route, data, ok = true, key) {
  ++calls
  step = route.split('/').at(-1) + ' #' + calls
  if (!/^http:\/\/127\.0\.0\.1:\d+$/.test(auth[root]) || !auth[role]) throw Error('Local isolated sessions required')
  const headers = {'content-type':'application/json',authorization:auth[role]}
  if (key) headers['Idempotency-Key'] = key
  const r = await fetch(auth[root] + route, { method:data?'POST':'GET',headers,body:data && JSON.stringify(data),
    redirect:'error',signal:AbortSignal.timeout(15000) })
  const result = await r.json()
  const correlation = r.headers.get('x-trace-id') || result.traceId
  if (!correlation || traces.has(correlation)) throw Error('Missing trace')
  traces.add(correlation)
  step += ' HTTP ' + r.status + ' ' + (/^[\w.-]{1,45}$/.test(result.code)? result.code:'-')
  if (ok && (!r.ok || !result.success || !result.data)) throw Error('Request failed')
  if (!ok && (result.success || result.data != null || r.status >= 500)) throw Error('Request not rejected')
  return ok ? result.data : result.code
}
const post5 = (op, data) => call('api','actor',stock+op,data)
async function verify() {
  const current = await post5('scope')
  check('A05 scope A',current.orgId==='850802000000000001' && current.subjectId==='51001' && current.duty==='owner')
  const org5 = { expectedOrgId:current.orgId }
  if (auth.phase==='Confirm') {
    const previous = JSON.parse(readFileSync(evidence))
    const work = await post5('page',{...org5,page:1,size:100,keyword:'2026-10'})
    for (const batch of batches) {
      const saved = previous[batch]
      const rows = work.items.filter(x=>x.plan.warehouse==='W01' && x.plan.category==='channel1' &&
        x.plan.cycle==='first' && x.plan.batchId===batch)
      equal(rows.length,1)
      const {task:t,history:h}=await post5('detail',{...org5,id:rows[0].id})
      equal(h.map(x=>x.action),['create','report','finance','approve','precheck'])
      equal(h.map(x=>x.version),[1,2,3,4,5])
      equal(h[0].count ?? null,null)
      equal(h[1].lines.slice(0,2).map(x=>x.code),['BOX-01','BOX-02'])
      equal(t.count.physicalIds.slice().sort(),saved.physical.slice().sort())
      equal(t.count.batch,100-saved.physical.length)
      const s = t.snapshot, source = saved.line
      for (const k of ['productId','sourceInstance','sourceKey','mappingVersion','unitRuleVersion','standardUnit','evidenceRef'])
        equal(s[k],source[k])
      for (const k of ['validFrom','validUntil']) equal(Date.parse(s[k]),Date.parse(source[k]))
      equal(t.plan.productCode,source.productCode)
      equal(Date.parse(t.plan.cutoff),Date.parse(source.occurredAt))
      equal(s.relationVersion,saved.relation)
      equal([t.version,s.book,s.etsCodes,s.etsComparable,t.count.total,t.approved,s.shipped,t.comparison.afterCutoff],
        [5,100,108,100,100,100,1,99])
      check(batch+' accepted through Chrome + A05 API, 5 immutable versions and precheck only',
        t.comparison.eligible && h[4].check.eligible && t.approvedVersion===4)
    }
  } else {
    const [a,b,sc] = await Promise.all([call('trace','ctalpha',trace+'scope',{}),
      call('trace','ctother',trace+'scope',{}),call('unit','maker',unit+'scope',{})])
    check('A03 M08 authorized on A and B',a.orgId==='73031001' && a.subjectId==='A' && a.actions.includes('M08') &&
      b.orgId==='73031002' && b.subjectId==='B' && b.actions.includes('M08'))
    check('A04 subject and original organization',sc.orgId==='189097691009093' && sc.subjectId==='401' &&
      sc.actions.includes('lookup') && sc.actions.includes('import'))
    const identify = (rawCode, occurredAt=at, role='ctalpha', org=a.orgId, ok=true) =>
      call('trace',role,trace+'identify',{expectedOrgId:org,scene:'M08',rawCode,occurredAt},ok)
    const historical = await identify('00Bottle-17','2025-12-31T23:59:59Z')
    const moved = await identify('00Bottle-17')
    const different = await identify('00Bottle-17',at,'ctother',b.orgId)
    check('Original mismatched rows retained for review, historical replacement and cross-organization isolation',
      historical.rootCodeId==='A-CaseA' && moved.rootCodeId==='A-CaseB' && historical.relationVersion!==moved.relationVersion &&
      historical.physicalItemId===moved.physicalItemId && different.physicalItemId!==moved.physicalItemId &&
      different.productId!==moved.productId && moved.productId!=='41001')
    await identify('00Bottle-17',at,'ctreader',a.orgId,false)
    await identify('00Bottle-17',at,'ctalpha',b.orgId,false)
    check('M08 denied to reader and outside original org, broken package blocked',(await identify('00Break-17')).status==='Broken')
    const importResult = await call('unit','maker',unit+'import',{expectedOrgId:sc.orgId},true,randomUUID())
    check('A04 fixed publication import or idempotent retry',[0,19].includes(importResult.affected))
    const lookup = (n, batchId, more={}, ok=true) => call('unit','maker',unit+'lookup',{
      subjectId:sc.subjectId,orgId:sc.orgId,sourceInstance:'SYN-A',sourceKey:'LINE-'+n,productCode:'00017',
      batchId,occurredAt:at,quantity:'2.0000',unit:'箱',version:1,...more},ok)
    for (const [n,batchId] of [[63,'NO-RULE'],[64,'OLD-01']]) {
      const missing=await lookup(n,batchId)
      check('LINE-'+n+' unavailable or expired, original amount preserved without a standard quantity',
        missing.status==='Pending' && missing.standardQuantity==null && missing.reason==='MissingRule' &&
        exact(missing.quantity,2) && missing.unit==='箱')
    }
    for (const mismatch of [{quantity:'3'},{occurredAt:seen},{productCode:'17'}]) equal(await lookup(61,batches[0],mismatch,false),'A04.Missing')
    console.log('PASS lookup is bound to authorized exact rows, not a converter')
    const input=[], summary={}
    for (const [i,batchId] of batches.entries()) {
      const row=await lookup(61+i,batchId)
      const quantity=(i+1)*12
      check(batchId+' 2.0000 boxes equivalent to '+quantity+' bottles, trial only',
        row.status==='Awaiting' && row.adoption==null && exact(row.quantity,2) &&
        exact(row.standardQuantity,quantity) && row.standardUnit==='瓶' &&
        row.mappingVersion==='101' && row.productId==='41001' &&
        Date.parse(row.occurredAt)===Date.parse(at) && Date.parse(row.observedAt)===Date.parse(seen) &&
        Date.parse(row.validFrom)<=Date.parse(at) && Date.parse(at)<Date.parse(row.validUntil))
      const root='I01-'+batchId+'-'
      const read=async alias=>{
        const r=await identify('00'+root+alias)
        if (r.status!=='Identified' || r.codeId!==root+alias || r.productId!==row.productId || r.batchId!==batchId ||
          r.sourceInstance!==row.sourceInstance || r.evidenceRef!==row.evidenceRef || r.mappingVersion!==row.mappingVersion ||
          r.relationVersion!=='R2' || Date.parse(r.occurredAt)!==Date.parse(at) || Date.parse(r.observedAt)!==Date.parse(seen) ||
          'sourceKey' in r || 'probeId' in r || 'rawCode' in r) throw Error('M08 identity mismatch')
        return r
      }
      const bottles = [], caps=[]
      for(let n=1;n<=100;++n) bottles.push(await read('BOT-'+number(n)))
      for(let n=1;n<=8;++n) caps.push(await read('CAP-'+number(n)))
      const raw=[...bottles,...caps]
      const distinct = new Set(raw.map(r=>r.physicalItemId))
      check(batchId+' 108 original code identities, 100 distinct bottles, cap/bottle pairs verified',
        new Set(raw.map(r=>r.codeId)).size===108 && distinct.size===100 &&
        caps.every((cap,index)=>cap.physicalItemId===bottles[index].physicalItemId && cap.rootCodeId===bottles[index].rootCodeId))
      const boxes=await Promise.all(['BOX-01','BOX-02'].map(read))
      const members=box=>bottles.filter(b=>b.rootCodeId===box.rootCodeId).map(b=>b.physicalItemId)
      const physical=boxes.flatMap(members)
      check(batchId+' two independently observed boxes, no member inferred',boxes.every(box=>members(box).length===quantity/2) &&
        new Set(physical).size===quantity)
      const partial=await read(i===0?'BOX-17':'BOX-09')
      check(batchId+' identified root with incomplete membership cannot be counted as full',
        members(partial).length===4 && members(partial).length<quantity/2)
      summary[batchId]={line:row,physical,relation:boxes[0].relationVersion,raw:raw.length,distinct:distinct.size}
      input.push({batchId,codes:boxes.map(x=>x.codeId.slice(root.length)),balance:distinct.size-physical.length})
    }
    writeFileSync(evidence, JSON.stringify(summary,null,2))
    writeFileSync(manifest, JSON.stringify(input,null,2))
  }
  check('all '+calls+' public calls have unique trace identifiers',calls===traces.size)
}
verify().catch(e=>{ console.error('FAIL',step,e.name,(e.stack||'').split('\n').filter(s=>s.includes('joint.mjs:')).map(s=>s.match(/joint.mjs:\d+/)?.[0]).join(' '));process.exitCode=1 })
