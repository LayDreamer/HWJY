// Dedicated local lab only. Browser contexts are ephemeral, outbound requests blocked.
const fs = require('node:fs'), path = require('node:path'), assert = require('node:assert/strict')
const { chromium } = require('playwright-core')
const { randomUUID } = require('node:crypto')
const base=path.resolve(__dirname,'../../../private'), mode=process.argv[2]
const state=JSON.parse(fs.readFileSync(path.join(base,'state.json')))
const out=path.resolve(__dirname,'../../../evidence'), shots=path.resolve(__dirname,'../../output/playwright')
const api='http://127.0.0.1:'+state.apiPort, web='http://127.0.0.1:'+state.webPort, root=api+'/api/admin/unit-review/'
const link=web+'/platform/system/g1-unit-review'
fs.mkdirSync(shots,{recursive:true})
let step='init', active, browser
function save(name,data){fs.writeFileSync(path.join(out,name+'.json'),JSON.stringify(data,null,2))}
function check(name,condition=true){step=name;assert.ok(condition);console.log('PASS',name)}
function fail(e){console.error('FAIL',step,e.name,(e.stack||'').split('\n').filter(s=>s.includes('accept.cjs:')).map(s=>s.match(/accept.cjs:\d+:\d+/)?.[0]).join(' '));process.exitCode=1}
const id=(p,key)=>p.getByTestId(key).first()
const action=(p,name)=>p.waitForResponse(r=>r.request().method()==='POST' && r.url()===root+name)
async function go(p){
  step='route';active=p
  await p.goto(link);await p.locator('.ur-panel').waitFor()
  await p.locator('.ur-stats').waitFor()
}
async function login(name){
  step='sign-in'
  const ctx=await browser.newContext({viewport:{width:1680,height:1060},serviceWorkers:'block',locale:'zh-CN'})
  await ctx.route('**/*',r=>[web,api].includes(new URL(r.request().url()).origin)?r.continue():r.abort())
  const page=active=await ctx.newPage()
  page.setDefaultTimeout(16000)
  let auth
  page.on('request',r=>{if(new URL(r.url()).origin===api && r.headers().authorization)auth=r.headers().authorization})
  page.on('pageerror',e=>console.log('pageerror',e.name))
  page.on('response',async r=>{
    const u=new URL(r.url())
    if(u.origin===api && r.request().method()==='POST'){
      let j=await r.json().catch(()=>({}))
      if(!j.success && u.pathname.startsWith('/api/'))console.log('status',r.status(),u.pathname.split('/').at(-1),String(j.code||'').slice(0,22))
    }
  })
  await page.goto(web)
  await page.getByPlaceholder('请输入账号').first().fill(name)
  await page.getByPlaceholder('请输入密码').first().fill(fs.readFileSync(path.join(base,name+'.key'),'utf8').trim())
  await page.locator('.login-content-submit:visible').first().click()
  await page.locator('.login-content-submit:visible').waitFor({state:'hidden'})
  await page.waitForFunction(()=>!location.href.includes('login'))
  await page.locator('.layout-container, .layout-navbars, .layout-main, .el-aside').first().waitFor({state:'attached'})
  assert.ok(auth)
  async function call(a,b,key,anon=false){
    const headers=anon?{}:{Authorization:auth}
    if(key)headers['Idempotency-Key']=key
    const r=await ctx.request.post(root+a,{headers,data:b,maxRedirects:0})
    const j=await r.json().catch(()=>({}))
    return {ok:j.success===true && r.status()===200,status:r.status(),code:j.code,data:j.data,trace:!!(j.traceId||r.headers()['x-trace-id'])}
  }
  async function get(a,b,key){
    step='api '+a
    const r=await call(a,b,key)
    if(!r.ok)console.log('status',a,r.status,r.code)
    assert.ok(r.ok && r.trace && r.data!=null)
    return r.data
  }
  const scope=await get('scope'), org={expectedOrgId:scope.orgId}
  const board=extra=>get('board',{...org,page:1,size:100,...extra})
  const detail=row=>get('detail',{...org,id:row.id})
  return {page,ctx,scope,org,board,detail,get,call}
}
async function shot(p,selector,name){
  await p.evaluate(()=>document.fonts.ready);await p.waitForTimeout(500)
  await p.locator(selector).first().screenshot({path:path.join(shots,name+'.png'),animations:'disabled'})
}
function row(b,k,source='SYN-A'){return b.items.find(x=>x.sourceKey==='LINE-'+k && x.sourceInstance===source)}
const cmd=(a,x,extra)=>({...a.org,id:x.id,expectedVersion:x.version,...extra})
function lookup(r){
  return Object.fromEntries(['subjectId','orgId','sourceInstance','sourceKey','productCode','batchId','occurredAt','quantity','unit'].map(k=>[k,r[k]??null]))
}
async function open(p,batch){
  step='open '+batch;active=p
  await id(p,'detail-'+batch).click()
  await p.locator('.ur-detail').waitFor()
}
async function button(p,a,evidence,choice){
  step='button '+a;active=p
  if(choice)await id(p,'decision-'+choice).click()
  if(evidence)await p.locator('input[data-testid=evidence], [data-testid=evidence] input').first().fill(evidence)
  const response=action(p,a)
  await id(p,'submit-'+a).click()
  const j=await (await response).json()
  if(!j.success)console.log('button rejected',j.code)
  assert.ok(j.success)
  await p.locator('.ur-detail .line-title').first().getByText('版本 '+j.data.version,{exact:true}).waitFor()
  check('browser '+a+' '+j.data.status,j.data.affected===1)
}
function sql(query){
  const r=require('node:child_process').spawnSync('pwsh',['-NoProfile','-File','tools/a04-lab/Lab.ps1','-Action','Sql'],{windowsHide:true,encoding:'utf8',input:query})
  if(r.status!==0)throw Error('SQL fixture failure')
  return r.stdout.trim()
}

async function main(){
  browser=await chromium.launch({channel:'chrome',headless:true,args:['--disable-background-networking']})
  const a=await login('maker')
  check('real login and scoped access',a.scope.actions.length===10 && a.scope.subjectId==='401')
  await go(a.page)
  check('board loaded')
  if(mode==='smoke'){console.log('rows',(await a.board()).total);return}
  if(mode==='loss')return loss(a)
  if(mode==='flow')return flow(a)
  if(mode==='controls')return controls(a)
  if(mode==='screens'||mode==='read')return verify(a)
  throw Error('mode')
}
main().catch(async e=>{
  fail(e)
  if(active)console.log('view',new URL(active.url()).pathname.split('/').at(-1),await active.locator('.ur-panel').count(),await active.locator('.ur-detail').count())
}).finally(()=>browser?.close())

async function flow(a){
  const p=a.page
  let b=await a.board()
  if(b.total===0){
    await shot(p,'.ur-panel','01-empty')
    const wait=action(p,'import')
    await id(p,'import').click()
    const j=await (await wait).json()
    if(!j.success)console.log('status import',j.code)
    check('browser import 15',j.success && j.data.affected===15)
    b=await a.board()
  }
  check('full source identities',b.total===15 && new Set(b.items.map(x=>x.id)).size===15)
  const old=row(b,'01'), newer=row(b,'02'), gap=row(b,'03')
  const initial=gap.version===1 && b.items.every(x=>x.version===1)
  if(initial){
    assert.deepEqual([b.total,b.comparable,b.incomparable,b.totals[0].standardQuantity],[15,4,11,'12'])
    save('before',b)
    await id(p,'totals').click()
    await p.locator('.ur-totals').waitFor()
    await shot(p,'.ur-panel','02-source')
    await id(p,'totals').click()
  }
  check('historical and current rules',old.standardQuantity==='12' && newer.standardQuantity==='24' && old.unitRuleVersion!==newer.unitRuleVersion)
  check('identical physical key isolated by instance',row(b,'01','SYN-B').reason==='MissingMapping' && row(b,'01','SYN-B').id!==old.id)
  check('same name distinct specs',row(b,'04').productName===old.productName && row(b,'04').productId!==old.productId && row(b,'04').reason==='SameNameDifferentSpec')
  check('return and reversal retained',row(b,'05').standardQuantity==='-12' && row(b,'06').standardQuantity==='-12')
  check('non-comparable never zero',b.items.filter(x=>x.reason).every(x=>x.standardQuantity==null))
  check('filter source', (await a.board({sourceInstance:'SYN-B'})).total===1)
  check('filter reason',(await a.board({reason:'RuleOverlap'})).total===1)
  check('filtered empty',(await a.board({batchId:'NO-ROW'})).total===0)
  const q=lookup(old)
  const reply=await a.get('lookup',q)
  check('A03 A05 B read contract',reply.evidenceRef==='TEST-REF-01' && reply.productId==='41001')
  save('lookup',{input:q,output:reply})
  for(const bad of [{productCode:'17'},{quantity:'2.0000000000000000000000000000000001'},{occurredAt:'2026-05-01T00:00:00'},{batchId:'NEW-01'},{subjectId:'402'}]){
    let r=await a.call('lookup',{...q,...bad})
    check('lookup fail closed '+Object.keys(bad)[0],!r.ok && !r.data)
  }
  const key=randomUUID()
  const repeated=await Promise.all([a.get('import',a.org,key),a.get('import',a.org,key)])
  assert.deepEqual(repeated[0],repeated[1])
  check('repeat import no new line',repeated[0].affected===0)
  check('missing key denied',!(await a.call('import',a.org)).ok)
  if(gap.version===1){
    check('unapproved rule absent',gap.reason==='MissingRule' && gap.standardQuantity==null)
    await open(p,'GAP-01')
    await id(p,'provenance').click()
    await shot(p,'.ur-detail','03-provenance')
    await p.getByRole('tab',{name:'核查与办理'}).click()
    await p.locator('input[data-testid=factor], [data-testid=factor] input').first().fill('8')
    await shot(p,'.ur-detail','04-supplement')
    await button(p,'propose','TEST-ADD-03')
    check('maker cannot self-review',await id(p,'submit-review').count()===0)
  }
  const reviewer=await login('reviewer')
  await go(reviewer.page)
  await open(reviewer.page,'GAP-01')
  const rp=reviewer.page
  let current=async()=>row(await a.board(),'03')
  if((await current()).status==='Submitted'){
    const denied=await a.call('review',cmd(a,await current(),{decision:'approve',evidenceRef:'TEST-SELF-03'}),randomUUID())
    check('self-review rejected by API',!denied.ok && (denied.code==='A04.Self'||denied.status===403))
    await shot(rp,'.ur-detail','05-review')
    await button(rp,'review','TEST-CHECK-03','approve')
  }
  if((await current()).status==='Reviewed')await button(rp,'queue')
  if((await current()).status==='Queued'){
    const before=await a.board()
    await button(rp,'replay')
    const after=await a.board()
    const changed=after.items.filter((x,i)=>JSON.stringify(x)!==JSON.stringify(before.items[i]))
    check('only target reprocessed',changed.length===1 && changed[0].id===gap.id)
    save('replay',{before,after,changed:changed.map(x=>x.sourceKey)})
  }
  if((await current()).status==='Awaiting'){
    const x=await current()
    check('missing downstream proof rejected',!(await reviewer.call('adopt',cmd(reviewer,x,{decision:'simulate'}),randomUUID())).ok)
    await button(rp,'adopt','TEST-USE-03')
  }
  await shot(rp,'.ur-detail','06-simulated')
  await id(rp,'history').click()
  await shot(rp,'.ur-detail','07-versions')
  const d=await reviewer.detail(gap)
  check('six revisions preserved',d.history.length===6 && d.row.status==='Closed' && d.row.standardQuantity==='16')
  check('previous result unchanged',(await reviewer.get('lookup',{...lookup(gap),version:1})).standardQuantity==null)
  check('late version rejected',!(await reviewer.call('replay',cmd(reviewer,{...d.row,version:4}),randomUUID())).ok)
  const after=await a.board()
  save('after',after);save('history',d)
  check('candidate totals after replay',after.comparable===5 && after.incomparable===10 && after.totals[0].standardQuantity==='28')
  check('import after close remains unchanged',(await a.get('import',a.org,randomUUID())).affected===0)
  assert.deepEqual(after,await a.board())
}

async function controls(a){
  const b=await a.board()
  const [r,o,read]=await Promise.all([login('reviewer'),login('other'),login('reader')])
  const denied=async (name,promise,expected)=>{
    const res=await promise
    if(res.ok || res.data!=null || expected && res.code!==expected)console.log('unexpected',name,res.status,res.code)
    check(name,!res.ok && res.data==null && (expected ? res.code===expected : res.status===401 || res.status===403 || res.code==='A04.Scope'))
  }
  const sample=row(b,'01')
  await denied('anonymous request',a.call('scope',{},null,true))
  await denied('reader cannot import',read.call('import',read.org,randomUUID()))
  await denied('reader cannot propose',read.call('propose',cmd(read,row(b,'09'),{decision:'dispose',evidenceRef:'TEST-READ-01'}),randomUUID()))
  await go(read.page)
  check('reader has no import button',await id(read.page,'import').count()===0)
  await shot(read.page,'.ur-panel','08-reader')
  check('second organization independent',o.scope.subjectId==='402' && a.scope.orgId!==o.scope.orgId)
  await o.get('import',o.org,randomUUID())
  const second=await o.board()
  check('same text code different product',row(second,'01').productCode===sample.productCode && row(second,'01').productId==='42001' && row(second,'01').id!==sample.id)
  save('secondary',{summary:[second.total,second.comparable,second.incomparable],lookup:await o.get('lookup',lookup(row(second,'01')))})
  await denied('cross-org detail',o.call('detail',{...o.org,id:sample.id}),'A04.Missing')
  await denied('cross-org write',o.call('adopt',{...o.org,id:sample.id,expectedVersion:1,decision:'simulate',evidenceRef:'TEST-USE-01'},randomUUID()),'A04.Missing')
  await denied('old organization page',a.call('import',o.org,randomUUID()))
  await denied('cross-subject lookup',o.call('lookup',lookup(sample)))
  await denied('wrong org filter',a.call('board',{...o.org,reason:'MissingTime'}))
  const target=row(b,'09')
  const before=await a.detail(target)
  const key=randomUUID(), data=cmd(a,target,{decision:'dispose',evidenceRef:'TEST-DIS-09'})
  if(target.status==='Pending'){
    const count=()=>sql("SELECT (SELECT COUNT(*) FROM std_ur_event),(SELECT COUNT(*) FROM std_ur_command),(SELECT SUM(revision) FROM std_ur_line)")
    const snap=count()
    step='evidence atomicity'
    try{
      sql("CREATE TRIGGER ur_lab_deny BEFORE INSERT ON std_ur_command FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Test receipt failure'")
      await denied('receipt error rejected',a.call('propose',data,key),'A04.Unavailable')
    }finally{sql('DROP TRIGGER IF EXISTS ur_lab_deny')}
    check('audit + line + command rolled back',snap===count())
    assert.deepEqual(before,await a.detail(target))
    const results=await Promise.all([a.get('propose',data,key),a.get('propose',data,key)])
    assert.deepEqual(results[0],results[1])
    check('retry after rollback exactly once',(await a.detail(target)).history.length===before.history.length+1)
    await denied('same key changed request',a.call('propose',{...data,evidenceRef:'TEST-DIS-10'},key),'A04.Conflict')
    await denied('same key different action',a.call('import',a.org,key),'A04.Conflict')
    const submitted=(await a.detail(target)).row
    const changed=await Promise.all(['approve','approve'].map((decision,i)=>r.call('review',
        cmd(r,submitted,{decision,evidenceRef:'TEST-RACE-0'+i}),randomUUID())))
    check('concurrent approval one winner',changed.filter(v=>v.ok).length===1 && changed.some(v=>v.code==='A04.Stale'))
    save('concurrency',changed)
  }
  const current=async()=>(await r.detail(target)).row
  if((await current()).status==='Reviewed')await r.get('queue',cmd(r,await current()),randomUUID())
  if((await current()).status==='Queued')await r.get('replay',cmd(r,await current()),randomUUID())
  if((await current()).status==='Awaiting'){
    await denied('cannot simulate adoption without standard unit',r.call('adopt',cmd(r,await current(),{decision:'simulate',evidenceRef:'TEST-USE-09'}),randomUUID()),'A04.Input')
    await r.get('adopt',cmd(r,await current(),{decision:'dispose',evidenceRef:'TEST-END-09'}),randomUUID())
  }
  const end=await r.detail(target)
  check('disposition still excluded',end.row.status==='Closed' && end.row.disposal && end.row.standardQuantity==null && end.row.reason==='MissingUnit')
  save('disposition',end)
  const idKey=randomUUID()
  await a.get('import',a.org,idKey)
  const uid='726122904000011',rid='726122904000021',org=a.scope.orgId
  const cases=[
    ['instance grant',"UPDATE std_ur_scope SET enabled=0 WHERE role_id="+rid+" AND source_instance='SYN-B'",
     "UPDATE std_ur_scope SET enabled=1 WHERE role_id="+rid+" AND source_instance='SYN-B'"],
    ['disabled user','UPDATE base_user SET Enabled=0 WHERE Id='+uid,'UPDATE base_user SET Enabled=1 WHERE Id='+uid],
    ['empty scope','UPDATE base_role SET DataScope=0 WHERE Id='+rid,'UPDATE base_role SET DataScope=3 WHERE Id='+rid],
    ['role removed','UPDATE base_user_role SET RoleId=726122904000024 WHERE UserId='+uid+' AND RoleId='+rid,'UPDATE base_user_role SET RoleId='+rid+' WHERE UserId='+uid+' AND RoleId=726122904000024'],
    ['org changed','UPDATE base_user SET OrgId='+o.scope.orgId+' WHERE Id='+uid,'UPDATE base_user SET OrgId='+org+' WHERE Id='+uid]
  ]
  for(const [what,off,on] of cases){
    step='revoke '+what
    try{
      sql(off)
      await denied(what+' blocks replay',a.call('import',a.org,idKey))
      if(what!=='role removed'){
        await denied(what+' blocks board',a.call('board',a.org))
        await denied(what+' blocks detail',a.call('detail',{...a.org,id:sample.id}))
        await denied(what+' blocks lookup',a.call('lookup',lookup(sample)))
      }
      if(what==='instance grant'){
        await id(a.page,'refresh').click()
        await a.page.locator('.ur-panel .el-alert--error').waitFor()
        check('browser clears revoked data',await a.page.locator('.ur-table .el-table__row').count()===0)
        await shot(a.page,'.ur-panel','09-revoked')
      }
    }finally{sql(on)}
    check(what+' restore',(await a.board()).total===15)
  }
  await id(a.page,'refresh').click()
  await a.page.locator('.ur-stats').waitFor()
  check('browser recovered')
  save('stable',await a.board())
}

async function verify(a){
  const b=await a.board(), prior=JSON.parse(fs.readFileSync(path.join(out,'stable.json')))
  assert.deepEqual(b,prior)
  check('restart board identical',b.total===15 && b.comparable===5 && b.incomparable===10)
  const reviewer=await login('reviewer')
  const d=await reviewer.detail(row(b,'03'))
  const maker=await a.detail(row(b,'03'))
  check('viewer-specific ownProposal',!d.row.ownProposal && maker.row.ownProposal)
  const common=x=>JSON.parse(JSON.stringify(x,(key,v)=>key==='ownProposal'?undefined:v))
  assert.deepEqual(common(maker),common(d))
  assert.deepEqual(d,JSON.parse(fs.readFileSync(path.join(out,'history.json'))))
  check('restart all versions identical',d.history.length===6)
  await id(a.page,'totals').click()
  await a.page.locator('.ur-totals').waitFor()
  await shot(a.page,'.ur-panel','10-restarted')
  await id(a.page,'totals').click()
  await id(a.page,'source').click()
  const filtered=action(a.page,'board')
  await a.page.locator('.el-select-dropdown__item:visible').filter({hasText:'SYN-B'}).first().click()
  await filtered
  await a.page.locator('.ur-table .el-table__row').first().waitFor()
  check('browser source filter',await a.page.locator('.ur-table .el-table__row').count()===1)
  await shot(a.page,'.ur-panel','11-filtered')
  await a.page.setViewportSize({width:1650,height:1800})
  await go(a.page)
  await open(a.page,'GAP-01')
  await id(a.page,'history').click()
  await a.page.locator('.ur-detail .revision').last().waitFor()
  await shot(a.page,'.ur-detail','07-versions')
  await a.page.setViewportSize({width:1600,height:960})
  await go(a.page)
  await id(a.page,'reason').click()
  const byReason=action(a.page,'board')
  await a.page.locator('.el-select-dropdown__item:visible').filter({hasText:'缺原单位'}).first().click()
  await byReason
  await a.page.locator('.ur-table .el-table__row').first().waitFor()
  check('browser reason filter',await a.page.locator('.ur-table .el-table__row').count()===1)
  await a.page.locator('.ur-table .el-table__row').first().getByText('查看详情').click()
  await a.page.locator('.ur-detail').waitFor()
  await shot(a.page,'.ur-detail','13-disposition')
}

async function loss(a){
  const p=a.page, before=await a.board()
  const rows=()=>Number(sql('SELECT COUNT(*) FROM std_ur_command'))
  const count=rows()
  let key, first
  step='lose committed response'
  await p.route(root+'import',async route=>{
    if(route.request().method()!=='POST')return route.continue()
    key=route.request().headers()['idempotency-key']
    const res=await route.fetch()
    first=await res.json()
    await route.abort('failed')
  })
  await id(p,'import').click()
  await id(p,'retry').waitFor()
  await shot(p,'.ur-panel','12-retry')
  await p.unroute(root+'import')
  check('first call committed before lost response',key && first.success && first.data.affected===0 && rows()===count+1)
  const response=action(p,'import')
  await id(p,'retry').click()
  const retry=await response
  check('same key on browser retry',retry.request().headers()['idempotency-key']===key)
  assert.deepEqual((await retry.json()).data,first.data)
  await p.locator('.ur-stats').waitFor()
  assert.deepEqual(before,await a.board())
  check('no duplicate receipt on recovery',rows()===count+1)
}
