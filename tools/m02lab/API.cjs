// Real password login and synthetic operations only. Never emit tokens, raw errors or request bodies.
const fs = require('node:fs'), path = require('node:path'), assert = require('node:assert/strict')
const lab = path.resolve(__dirname,'../../../Lab'), output = path.resolve(lab,'../Checks')
const state = JSON.parse(fs.readFileSync(path.join(lab,'state.json'),'utf8'))
if (!/^m02-[a-f0-9]+$/.test(state.tag) || !Number.isInteger(state.api) || state.api < 20000 || !process.argv.includes('--local')) throw Error('M02 only')
const origin = 'http://127.0.0.1:' + state.api
const url = origin + '/api/admin/campaign-design/'
const uuid = () => crypto.randomUUID()
const tag = uuid().slice(0,6)
const tests = []
let step='init'
function check(title, ok) {
  if(!ok) throw Error('check: '+title)
  tests.push(title)
  console.log('PASS',title)
}
async function login(name) {
  const login = await fetch(origin+'/api/admin/auth/login',{method:'POST',redirect:'error',headers:{'Content-Type':'application/json'},
    body:JSON.stringify({userName:name,password:fs.readFileSync(path.join(lab,name+'.key'),'utf8').trim()})}).then(r=>r.json())
  if(!login.data?.accessToken) throw Error('password login failed')
  let scope
  async function request(op,data={},key=uuid()) {
    step=name+'/'+op+'/'+(data.action||'')
    const headers={Authorization:'Bearer '+login.data.accessToken,'Content-Type':'application/json'}
    if(key) headers['Idempotency-Key']=key
    const r=await fetch(url+op,{redirect:'error',method:op==='scope'?'GET':'POST',headers,
      body:op==='scope'?undefined:JSON.stringify({expectedOrgId:scope.orgId,...data})})
    const json=await r.json().catch(()=>({}))
    return {ok:r.ok && json.success===true,status:r.status,code:String(json.code||'').slice(0,48),
      value:json.data,trace:!!(json.traceId||r.headers.get('x-trace-id')),cache:r.headers.get('cache-control')}
  }
  async function call(...args){
    const response = await request(...args)
    if (!response.ok) throw Error('failed HTTP '+response.status+' '+response.code)
    return response.value
  }
  scope = await call('scope')
  return {scope,call,request}
}
async function suite(){
  const [a,b,v,f]=await Promise.all(['owner','reviewer','viewer','foreignorg'].map(login))
  const name='春季演练-'+tag
  const config=a.scope.examples.cash
  const input={action:'create',name,kind:'template',config}
  check('four authenticated identities and distinct organizations',a.scope.orgId!==f.scope.orgId && !a.scope.permissions.includes('review') && b.scope.permissions.includes('review')&&!v.scope.permissions.includes('edit'))
  const anon=await fetch(url+'scope',{redirect:'manual'})
  check('anonymous denied',anon.status===401||anon.status===403||!(await anon.json()).success)
  const denied=async(title,client,op,data,code,key)=>{
    const result=await client.request(op,data,key)
    if(result.ok || result.status>=500 || code && result.code!==code)throw Error(title+' '+result.status+' '+result.code)
    check(title,true)
  }
  await denied('no write privilege',v,'edit',input)
  await denied('key required',a,'edit',input,'M02.Key',null)
  await denied('unknown rule fields denied',a,'edit',{...input,config:{...config,unknown:'outside'}})
  await denied('invalid expression denied',a,'edit',{...input,config:{...config,components:['cash()']}})
  await denied('initial organization required',a,'list',{expectedOrgId:f.scope.orgId})
  const key=uuid()
  const [one,two]=await Promise.all([a.call('edit',input,key),a.call('edit',input,key)])
  check('concurrent duplicate creation returns original receipt',one.id===two.id && one.revision===1 && one.revision===two.revision && typeof one.id==='string')
  await denied('changed request conflicts',a,'edit',{...input,name:'不同内容'},'M02.Conflict',key)
  check('search total scoped', (await a.call('list',{keyword:name})).total===1 && (await f.call('list',{keyword:name})).total===0)
  await denied('foreign detail denied',f,'detail',one)
  await denied('foreign edit denied',f,'edit',{...one,action:'submit'})
  await denied('nonowner cannot change draft',b,'edit',{...one,action:'submit'})
  await denied('recipient cannot read configuration details',v,'detail',one)
  const command=(client,ver,action,fields={})=>client.call('edit',{...ver,action,...fields})
  const submit=ver=>command(a,ver,'submit')
  const approve=ver=>b.call('review',{...ver,action:'approve'})
  const copy=(ver,kind)=>command(a,ver,'copy',{kind,name:kind+'-'+tag})
  const detail=ver=>a.call('detail',ver)
  let x=await submit(one)
  await denied('review privilege separate',a,'review',{...x,action:'approve'})
  x=await b.call('review',{...x,action:'reject'})
  check('reject restores draft',(await detail(x)).status==='draft')
  x=await command(a,await submit(x),'withdraw')
  const template=await approve(await submit(x))
  check('frozen approved template', (await detail(template)).status==='approved')
  await denied('approved version rejects edits',a,'edit',{...template,action:'save',config,name})
  let p=await copy(template,'plan')
  const reset=(await detail(p)).config
  check('plan requires region roster time budget and authority again', !reset.groups[0].region && !reset.groups[0].roster && !reset.start && !reset.account && !reset.authorization && reset.requestedCents===0 && reset.material===config.material)
  await denied('incomplete copy cannot submit',a,'edit',{...p,action:'submit'})
  const save=(ver,c)=>command(a,ver,'save',{config:c,name})
  p=await approve(await submit(await save(p,config)))
  let campaign=await copy(p,'campaign')
  const id=campaign.id
  const short={...config,availableCents:1499900}
  const competing=await Promise.all([0,1].map(()=>a.request('edit',{...campaign,action:'save',name,config:short})))
  check('optimistic concurrency exactly one writer', competing.filter(r=>r.ok).length===1 && competing.some(r=>r.code==='M02.Stale'))
  campaign=competing.find(r=>r.ok).value
  const trial=c=>a.call('trial',{...campaign,config:c})
  const gap=await trial(short)
  check('14999 vs 15000 leaves 100 cents',gap.budget.gapCents===100 && !gap.valid)
  await denied('underfunded application blocked',a,'edit',{...campaign,action:'submit'})
  const kept=await detail(campaign)
  check('no half revision and original request retained',kept.history.length===2 && kept.config.requestedCents===1500000)
  const raised={...config,availableCents:1600000,requestedCents:1600000}
  check('16000 invalidates old authorization',(await trial(raised)).issues.some(i=>i.code==='REAPPLY'))
  const funded={...raised,authorization:'TEST-16000'}
  check('fresh evidence and balance pass',(await trial(funded)).valid)
  campaign=await save(campaign,funded)
  const scan=async(client,ver,sample)=>client.call('preview',{...ver,sample})
  for(const [sample,expected] of Object.entries({old:'hit',new:'excluded',other:'excluded',unknown:'pending',archive:'pending',used:'excluded',begin:'hit',end:'excluded'})){
    const result=await scan(a,campaign,sample)
    check('simulation '+sample+' = '+expected,result.trial.groups[0].status===expected && result.revision===campaign.revision)
  }
  const grant=async(ver,ms)=>a.call('authorize',{...ver,action:'grant',userId:v.scope.userId,until:new Date(Date.now()+ms).toISOString()})
  const rejectOld=async(title,ver)=>denied(title,v,'preview',{...ver,sample:'old'},'M02.Expired')
  await rejectOld('no implicit preview access',campaign)
  await grant(campaign,60000)
  const page=await scan(v,campaign,'old')
  check('recipient sees same version and redacted internal references',page.trial.groups[0].status==='hit' && !('account' in page.config) && !('requestedCents' in page.config) && !('budget' in page.trial) && !('value' in page.config.pools[0].prizes[0]) && page.until && page.author && (await v.call('inbox')).some(r=>r.id===id))
  await a.call('authorize',{...campaign,action:'revoke',userId:v.scope.userId})
  await rejectOld('revoked open page denied',campaign)
  await grant(campaign,1200)
  await new Promise(r=>setTimeout(r,1500))
  await rejectOld('expired open page denied',campaign)
  await grant(campaign,60000)
  const old=campaign
  campaign=await save(campaign,funded)
  await rejectOld('superseded open page denied',old)
  await rejectOld('new revision never inherits preview recipients',campaign)
  const frozen=await approve(await submit(campaign))
  const revised=await command(a,frozen,'revise')
  check('same activity revision and historical approval preserved',revised.id===id && (await detail(frozen)).status==='approved' && (await detail(revised)).basisRevision===frozen.revision)
  const changed=await save(revised,config)
  check('material responsibility change clears review basis',(await detail(changed)).basisRevision===0)
  const off=await command(a,template,'disable')
  await denied('disabled template prevents new campaigns',a,'edit',{...off,action:'copy',kind:'campaign',name})
  await denied('disabled template blocks dependent submission',a,'edit',{...changed,action:'submit'})
  check('history survives template stop',(await detail(template)).enabled && (await detail(frozen)).config.requestedCents===1600000)
  await command(a,off,'enable')
  const restored=await detail(changed)
  check('history contiguous and original snapshot unchanged',restored.history.length===changed.revision && !((await detail({id,revision:1})).config.account))
  const audit=await a.request('preview',{...changed,sample:'old'})
  check('response private with trace',audit.trace && audit.cache.includes('no-store'))
  check('repeated simulation leaves no new revision',(await detail(changed)).history.length===changed.revision)
  fs.writeFileSync(path.join(lab,'last-run.json'),JSON.stringify({id,revision:changed.revision,template:template.id,tag}))
  fs.writeFileSync(path.join(output,'api-results.json'),JSON.stringify({tests,example:{template:template.revision,plan:p.revision,campaign:frozen.revision,gap:gap.budget,restored:restored.history.map(({revision,status,operation,basisRevision})=>({revision,status,operation,basisRevision}))}},null,2))
}
if (require.main===module) suite().catch(e=>{console.error('FAIL',step,e.message.slice(0,110));process.exitCode=1})
module.exports={login,lab,state,output}

