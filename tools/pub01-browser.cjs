// Run from Source after the dedicated package's Fixtures and Start steps.
// No browser profile, session, SQL row or credential is persisted.
const {chromium}=require('playwright-core')
const {readFileSync,mkdirSync,writeFileSync}=require('node:fs')
const path=require('node:path')
const {execFileSync}=require('node:child_process')
const assert=require('node:assert/strict')
const {randomUUID}=require('node:crypto')
const {A,B,actors,createLedger,contend}=require('./pub01-ledger.cjs')
const dir=path.resolve(process.argv[2])
const out=path.resolve(process.argv[3])
const origin='http://127.0.0.1:19511'
const list=origin+'/platform/system/catalog'
const trial=JSON.parse(readFileSync(path.join(dir,'.pub01/identity.json')))
const cases=[]
const ledger=createLedger(sql,check)
mkdirSync(out,{recursive:true})
let stage='proof',browser
function check(name, ok, details={}) {
  stage=name
  if(!ok)throw Error('assert')
  cases.push({name,...details})
  writeFileSync(path.join(out,'cases.json'),JSON.stringify(cases,null,2))
  console.log('PASS',name)
}
function sql(statement) {
  const result=execFileSync('docker',['exec','-i',trial.id,'bash','/opt/hwjy/mysql-local.sh','-N','-B','admincore_host'],
    {input:statement,encoding:'utf8',stdio:['pipe','pipe','pipe']})
  return result.trim()
}
function proof(){
  assert.match(trial.project,/^hwjyt[a-f0-9]{32}$/)
  assert.match(trial.id,/^[a-f0-9]{64}$/)
  assert.equal(trial.port,33307)
  const inspect=id=>JSON.parse(execFileSync('docker',['inspect',id],{encoding:'utf8'}))[0]
  const db=inspect(trial.id)
  const web=inspect(trial.project+'-web-1')
  const api=inspect(trial.project+'-api-1')
  for (const [c,port,mapping] of [[db,33307,33307],[api,18010,19512],[web,80,19511]]) {
    assert.equal(c.Config.Labels['com.docker.compose.project'],trial.project)
    assert.equal(c.State.Health.Status,'healthy')
    assert.deepEqual(c.NetworkSettings.Ports[port+'/tcp'],[{HostIp:'127.0.0.1',HostPort:String(mapping)}])
    assert.deepEqual(Object.keys(c.NetworkSettings.Networks),[trial.project+'_default'])
  }
  assert.equal(db.Mounts.find(x=>x.Destination==='/var/lib/mysql').Name,trial.project+'_data')
  assert.equal(sql('select @@server_uuid'),trial.serverUuid)
  assert.equal(path.resolve(db.Config.Labels['com.docker.compose.project.working_dir']),path.join(dir,'deploy','dev'))
  if(process.argv[4]!=='probe'){
    assert.equal(sql('select (select count(*) from pub_catalog_item)+(select count(*) from pub_catalog_audit)'),'0','fresh catalog required')
  }
  check('dedicated Docker identities, loopback, healthy',true)
}
const prefix='/api/admin/catalog/'
async function login(name) {
  stage='login '+name
  const page=await browser.newPage({viewport:{width:1440,height:920},locale:'zh-CN'})
  page.setDefaultTimeout(12000)
  await page.route('**/*',r=>new URL(r.request().url()).origin===origin?r.continue():r.abort())
  let auth,expectedOrgId
  page.on('request',r=>{if(new URL(r.url()).origin===origin && r.headers().authorization)auth=r.headers().authorization})
  page.on('response',async r=>{
    const p=new URL(r.url()).pathname
    if(p.startsWith('/api/') && (r.status()>=400 || p.startsWith(prefix) || p.endsWith('/login'))){
      const j=await r.json().catch(()=>({}))
      console.log('UI',p,r.status(),j.success,j.code)
    }
  })
  page.on('pageerror',e=>console.log('browser error',e.name))
  await page.goto(origin)
  const input=page.locator('.login-content-form input:visible')
  await input.first().fill(name)
  await input.last().fill(readFileSync(path.join(dir,'.pub01',trial.project,name),'utf8').trim())
  await page.locator('.login-content-submit:visible').first().click()
  await page.locator('.login-content-submit:visible').first().waitFor({state:'hidden'})
  await page.waitForURL(url=>!url.pathname.includes('login'))
  await page.waitForLoadState('networkidle')
  check(stage,!!auth)
  const call=async (action,query={},body,key=randomUUID())=>{
    const bound=action==='scope'?{...query}:{expectedOrgId,...query}
    const search=new URLSearchParams()
    for(const [k,v] of Object.entries(bound)) {
      if(v!=null) for(const value of [v].flat())search.append(k,value)
    }
    const url=origin+prefix+action+'?'+search
    const post=['create','edit','enable','disable'].includes(action)
    const r=await page.request.fetch(url,{method:post?'POST':'GET',headers:{Authorization:auth,...post&&key?{'Idempotency-Key':key}:{}},data:body,maxRedirects:0})
    const j=await r.json().catch(()=>({}))
    const trace=r.headers()['x-trace-id']
    assert.ok(trace && (j.success===true || (j.success===false && j.traceId===trace)),'missing or inconsistent trace')
    if(action==='scope' && j.success && !expectedOrgId)expectedOrgId=j.data.orgId
    if(post)ledger.record(name,action,bound,body,key,j)
    const summary={action,http:r.status(),success:j.success,code:j.code,trace:!!j.traceId,traceHeader:!!trace}
    console.log('API',name,JSON.stringify(summary))
    return {j,summary}
  }
  return {page,call}
}
async function shot(page,name){
  await page.locator('.el-message:visible').first().waitFor({state:'hidden'})
  await page.waitForTimeout(350)
  await page.locator('.catalog').screenshot({path:path.join(out,name+'.png')})
}
function verifyOpenApi(schema,routes) {
  const paths=Object.fromEntries(routes)
  const params=(op,name)=>op.parameters?.find(p=>p.name===name)
  for(const [url,methods] of routes){
    const action=url.split('/').pop()
    const op=methods.post||methods.get
    const org=params(op,'expectedOrgId')
    assert.ok(op.description.includes('api:admin:catalog:'+action))
    assert.ok(op.security?.some(rule=>Object.hasOwn(rule,'Bearer')))
    assert.ok(action==='scope'?!org:org?.in==='query' && org.required && org.schema.type==='string')
    for(const status of ['200','401','403','500']){
      const response=op.responses[status]
      assert.ok(response?.headers?.['X-Trace-Id'] && response.content['application/json'].schema)
    }
    assert.ok(op.responses[401].description.includes('P0.Unauthorized') && op.responses[403].description.includes('P0.Forbidden') && op.responses[403].description.includes('Pub.Scope'))
    if(action!=='scope')assert.deepEqual(params(op,'kind').schema.enum,['unit','product'])
    if(methods.post){
      const key=params(op,'Idempotency-Key')
      assert.ok(key?.required && key.in==='header' && key.schema.format==='uuid' && key.schema.pattern)
      assert.ok(op.responses[200].description.includes('Pub.Conflict') && op.responses[200].description.includes('Pub.Request'))
      if(['create','edit'].includes(action))assert.ok(op.requestBody.required)
    }
    if(['page','options'].includes(action)){
      const page=params(op,'page').schema,size=params(op,'size').schema
      assert.deepEqual([page.minimum,page.maximum,page.default,size.minimum,size.maximum,size.default,params(op,'keyword').schema.maxLength],[1,100000,1,1,100,20,60])
    }
  }
  const schemas={}
  function resolve(value){
    if(!value || typeof value!=='object')return
    if(value.$ref){
      const name=value.$ref.split('/').pop()
      if(!schemas[name]){
        schemas[name]=schema.components.schemas[name]
        assert.ok(schemas[name])
        resolve(schemas[name])
      }
    }
    Object.values(value).forEach(resolve)
  }
  resolve(paths)
  assert.ok(schemas.ResponseStatusData.properties.traceId && schemas.ResultOutputString.properties.traceId)
  const {type,name, in:location}=schema.components.securitySchemes.Bearer
  writeFileSync(path.join(out,'catalog.openapi.json'),JSON.stringify({
    openapi:schema.openapi,info:{title:'组织商品与单位',version:'PUB-01-R1'},paths,
    components:{schemas,securitySchemes:{Bearer:{type,name,in:location}}}
  },null,2))
  check('live permissions, required organization and UUID headers, paging, errors and trace',true,{operations:routes.length,schemas:Object.keys(schemas).length})
}

async function drift(a,ui,dialog,enter,fill,product,pid,uid,suffix,good,bad){
  const p=a.page
  const org=next=>{
    assert.ok([A,B].includes(next))
    sql('START TRANSACTION; UPDATE base_user SET OrgId='+next+' WHERE Id='+actors.pubalpha+
      '; UPDATE base_user_org SET OrgId='+next+' WHERE UserId='+actors.pubalpha+'; COMMIT;')
  }
  const cleared=async name=>{
    await ui.locator('.el-alert').first().waitFor()
    await dialog.waitFor({state:'hidden'})
    await ui.locator('.org').waitFor({state:'detached'})
    await ui.locator('tr.el-table__row').first().waitFor({state:'hidden'})
    check(name,!(await ui.innerText()).includes(product) &&
      await ui.locator('form input').inputValue()==='' && !(await p.locator('.el-select-dropdown__item:visible').count()) &&
      !(await ui.locator('.retry-action').count()))
  }
  const reload=async()=>{
    org(A)
    await enter('查询')
    await ui.locator('.org').filter({hasText:'样例甲厂'}).waitFor()
  }
  const assertLive=async()=>{
    const {j}=await a.call('scope')
    assert.equal(j.data.orgId,B)
    const live=await a.call('page',{kind:'unit',expectedOrgId:B})
    assert.ok(live.j.success&&live.j.data.total===1)
  }
  // Record the actual server result, then fail delivery to the page. The browser must retry by user action only.
  const drop=async(action,click)=>{
    const pattern='**'+prefix+action+'*'
    let request,answer
    await p.route(pattern,async route=>{
      request=route.request()
      const res=await route.fetch({maxRedirects:0})
      answer=await res.json()
      await route.abort('timedout')
    },{times:1})
    const failed=p.waitForEvent('requestfailed',{predicate:req=>req.url().includes(prefix+action)})
    await click()
    await failed
    assert.ok(answer?.success && typeof answer.data==='string')
    ledger.fromUi('pubalpha',request,answer)
    return {request,id:answer.data,key:request.headers()['idempotency-key']}
  }
  const query={kind:'product'},edit={code:product,name:'样例饮品',spec:'500 mL × 6',unitId:uid}
  const target={...query,id:pid,revision:4}
  const unit={kind:'unit'},lostBody={code:'00R'+suffix,name:'样例重试件',spec:'',unitId:null}
  const writes=[['create',unit,{...lostBody,code:'00S'+suffix}],['edit',target,edit],['disable',target],['enable',target]]
  const all=[['page',{...query,page:2,size:1}],['detail',{...query,id:pid}],['options',unit],...writes]
  const before=ledger.fingerprint()
  for(const [action,args,body] of all){
    await bad('missing organization '+action,a.call(action,{...args,expectedOrgId:null},body),'Pub.Scope',403)
  }
  for(const value of [[A,A],[A,B],'0'+A,'']) {
    await bad('noncanonical organization '+(Array.isArray(value)?(value[1]===B?'ambiguous':'repeated'):value?'padded':'empty'),
      a.call('page',{kind:'unit',expectedOrgId:value}),'Pub.Scope',403)
  }
  for(const [action,args,body] of writes) {
    await bad('required key '+action,a.call(action,args,body,''),'Pub.Request')
    await bad('nil key '+action,a.call(action,args,body,'00000000-0000-0000-0000-000000000000'),'Pub.Request')
  }
  for(const [action,args] of [['page',{page:0}],['page',{page:100001}],['options',{size:0}],['options',{keyword:'x'.repeat(61)}]]){
    await bad(action+' rejects '+Object.keys(args)[0]+' outside contract '+(args.page??''),a.call(action,{...unit,...args}),'Pub.Query')
  }
  await good('max page size and keyword length',a.call('options',{...unit,page:100000,size:100,keyword:'x'.repeat(60)}))
  check('contract failures preserved all rows',ledger.fingerprint()===before)
  try{
    stage='old organization API matrix'
    org(B)
    await assertLive()
    for(const [action,args,body] of all)
      await bad('stale organization '+action,a.call(action,args,body),'Pub.Scope',403)
    check('stale organization rejected, new live grant works, no effects',ledger.fingerprint()===before)
    const row=ui.locator('tr').filter({hasText:product}).first()
    await row.getByText('详情').click()
    await cleared('stale detail clears list and editor')
    await reload()
    await row.getByText('编辑').click()
    await dialog.locator('.el-form-item input').nth(2).fill('501 mL')
    org(B)
    const rejectedEdit=p.waitForResponse(r=>r.url().includes(prefix+'edit'))
    await dialog.getByText('保存',{exact:true}).click()
    const editResult=await rejectedEdit
    const rejectedBody=await editResult.json()
    ledger.fromUi('pubalpha',editResult.request(),rejectedBody)
    check('old open editor rejected with trace',editResult.status()===403 && rejectedBody.code==='Pub.Scope' && !!rejectedBody.traceId)
    await cleared('old open editor purged')
    await reload()
    // A successful response already generated for A is delivered after the scope rejection for B.
    stage='delayed unit options'
    let release,ready,finish
    const held=new Promise(resolve=>{release=resolve})
    const arrived=new Promise(resolve=>{ready=resolve})
    const finished=new Promise(resolve=>{finish=resolve})
    await p.route('**'+prefix+'options*',async route=>{
      try{
        const res=await route.fetch({maxRedirects:0})
        const data=await res.json()
        ready(data.success&&data.data?.items?.some(item=>item.id===uid))
        await held
        await route.fulfill({response:res})
      }finally{finish()}
    },{times:1})
    try{
      await enter('新增商品')
      await dialog.locator('.el-select').click()
      const ok=await Promise.race([arrived,new Promise(resolve=>{const t=setTimeout(()=>resolve(false),10000);t.unref()})])
      assert.ok(ok,'old successful unit list must be in flight')
      org(B)
      const refused=p.waitForResponse(r=>r.url().includes(prefix+'options') && r.status()===403)
      await dialog.locator('.el-select input').first().fill('U')
      assert.equal((await (await refused).json()).code,'Pub.Scope')
      await cleared('stale unit options close form and candidates')
    }finally{release()}
    await finished
    await p.waitForLoadState('networkidle')
    await cleared('late successful options cannot repopulate')
    await reload()
    await ui.locator('form input').fill(product)
    org(B)
    await enter('查询')
    await cleared('search detects switch and clears original filters')
    check('browser rejections leave catalog unchanged',ledger.fingerprint()===before)
    await reload()
    await enter('单位')
    await enter('新增单位')
    await fill([lostBody.code,lostBody.name])
    const save=()=>dialog.getByText('保存',{exact:true}).click()
    stage='lost original create'
    const lost=await drop('create',save)
    await dialog.getByText(/保存结果尚未确认/).waitFor()
    const saved=ledger.reconcile('create committed but response dropped',6)
    assert.equal(saved.events,15)
    const once=ledger.fingerprint()
    org(B)
    await assertLive()
    const retry=p.waitForResponse(r=>r.url().includes(prefix+'create'))
    await save()
    const response=await retry,req=response.request(),result=await response.json()
    ledger.fromUi('pubalpha',req,result)
    check('dropped response retry unchanged key, body, organization',req.headers()['idempotency-key']===lost.key &&
      req.postData()===lost.request.postData() && new URL(req.url()).searchParams.get('expectedOrgId')===A)
    check('switched retry rejected without second write',response.status()===403 &&
      result.code==='Pub.Scope' && !!result.traceId && ledger.fingerprint()===once)
    await cleared('rejected retry discards pending command and editor')
    await shot(p,'07-org-drift')
    await bad('rebinding same command key to B also rejected',a.call('create',{...unit,expectedOrgId:B},lostBody,lost.key),'Pub.Conflict')
    check('rebound retry and old request no second receipt',ledger.fingerprint()===once)
    await reload()
    const repeat=await good('return to A and replay original',a.call('create',unit,lostBody,lost.key))
    check('same original id and unchanged all fields',repeat===lost.id && ledger.fingerprint()===once)
    const pendingRow=ui.locator('tr').filter({hasText:lostBody.code}).first()
    const toggle=async(label,action)=>{
      await pendingRow.getByText(label,{exact:true}).click()
      const lostToggle=await drop(action,()=>p.getByRole('button',{name:'确认'+label}).click())
      await ui.locator('.retry-action').waitFor()
      if(action==='enable')org(B)
      const replay=p.waitForResponse(r=>r.url().includes(prefix+action))
      await ui.locator('.retry-action').click()
      const res=await replay,j=await res.json()
      ledger.fromUi('pubalpha',res.request(),j)
      check('toggle retry pinned '+action,res.request().headers()['idempotency-key']===lostToggle.key &&
        new URL(res.url()).searchParams.get('expectedOrgId')===A &&
        (action==='disable'?j.success&&j.data===lost.id:res.status()===403&&j.code==='Pub.Scope'&&!!j.traceId))
    }
    await toggle('停用','disable')
    await pendingRow.getByText('已停用').waitFor()
    await toggle('启用','enable')
    await cleared('switched enable retry cleared')
    await reload()
    await pendingRow.getByText('已启用').waitFor()
    await shot(p,'08-restored')
  }finally{org(A)}
}

async function main(){
  proof()
  browser=await chromium.launch({channel:'chrome',headless:true})
  const a=await login('pubalpha')
  const schema=await (await a.page.request.get(origin+'/doc/admin/swagger/admin/swagger.json')).json()
  const routes=Object.entries(schema.paths).filter(([key])=>key.startsWith(prefix))
  check('live OpenAPI has eight routes',routes.length===8,{routes:routes.map(([key,value])=>Object.keys(value)[0]+' '+key)})
  const docs=routes.filter(([,api])=>api.post).map(([,api])=>api.post.parameters?.some(p=>p.in==='header' && p.name==='Idempotency-Key'))
  check('four documented write headers',docs.length===4 && docs.every(Boolean))
  verifyOpenApi(schema,routes)
  const p=a.page
  const scope=await a.call('scope')
  check('scope A',scope.j.data?.orgName==='样例甲厂',scope.summary)
  await p.goto(list)
  await p.locator('.catalog .org').waitFor()
  const ui=p.locator('.catalog')
  check('organization and editor', (await ui.innerText()).includes('样例甲厂') && await ui.getByText('新增商品').isVisible())
  const initial=await a.call('page',{kind:'product'})
  check('list available',initial.j.success,initial.summary)
  if(process.argv[4]==='probe')return
  const suffix=String(Date.now()).slice(-6)
  const unit='00U'+suffix,product='00P'+suffix,prod2='00Q'+suffix
  const enter=async name=>ui.getByText(name,{exact:true}).first().click()
  const dialog=p.locator('.el-dialog:visible')
  async function fill(values){
    const fields=dialog.locator('.el-form-item input')
    for(let i=0;i<values.length;i++)await fields.nth(i).fill(values[i])
  }
  async function save(){
    const done=p.waitForResponse(r=>/catalog\/(create|edit)/.test(r.url()))
    await dialog.getByText('保存',{exact:true}).click()
    const r=await done
    const response=await r.json()
    ledger.fromUi('pubalpha',r.request(),response)
    check(stage+' saved',response.success && typeof response.data==='string',{http:r.status()})
    await dialog.waitFor({state:'hidden'})
    return response.data
  }
  stage='UI unit'
  await enter('单位')
  await enter('新增单位')
  await fill([unit,'样例箱'])
  const uid=await save()
  await ui.getByText(unit,{exact:true}).first().waitFor()
  await shot(p,'01-unit')
  stage='UI product'
  await enter('商品')
  await enter('新增商品')
  await fill([product,'样例饮品','500 mL'])
  await dialog.locator('.el-select').click()
  await p.locator('.el-select-dropdown__item:visible').filter({hasText:unit}).first().click()
  const pid=await save()
  const row=ui.locator('tr').filter({hasText:product}).first()
  await row.waitFor()
  stage='UI detail'
  await row.getByText('详情').click()
  await dialog.getByText('500 mL',{exact:true}).waitFor()
  await dialog.screenshot({path:path.join(out,'02-detail.png')})
  await dialog.locator('.el-dialog__headerbtn').click()
  await dialog.waitFor({state:'hidden'})
  stage='UI edit'
  await row.getByText('编辑').click()
  await dialog.locator('.el-form-item input').nth(2).fill('500 mL × 6')
  check('editor saved same ID',await save()===pid)
  for(const [action,label] of [['停用','已停用'],['启用','已启用']]){
    stage='UI '+action
    await row.getByText(action,{exact:true}).click()
    const statusRequest=p.waitForResponse(r=>r.url().includes(prefix+(action==='停用'?'disable':'enable')))
    await p.getByRole('button',{name:'确认'+action}).click()
    const change=await statusRequest
    ledger.fromUi('pubalpha',change.request(),await change.json())
    await row.getByText(label,{exact:true}).waitFor()
    const data=await a.call('options',{kind:'product',keyword:product})
    check('enabled-only dropdown '+action,data.j.success && data.j.data.total===(action==='停用'?0:1),data.summary)
    check('UI '+action,true)
  }
  await shot(p,'03-editor')
  const good=async(name,req)=>{
    const {j,summary}=await req
    check(name,j.success===true && summary.http===200,summary)
    return j.data
  }
  const bad=async(name,req,code,http=200)=>{
    const {j,summary}=await req
    check(name,j.success===false && summary.http===http && j.code===code && !j.data && summary.trace,summary)
  }
  const unitQuery={kind:'unit'},prodQuery={kind:'product'}
  const body={code:prod2,name:'样例饮品',spec:'750 mL',unitId:uid}
  const key=randomUUID()
  const duplicate=await Promise.all([1,2].map(()=>a.call('create',prodQuery,body,key)))
  check('simultaneous replay one ID',duplicate.every(r=>r.j.success)&&duplicate[0].j.data===duplicate[1].j.data)
  const pid2=duplicate[0].j.data
  await bad('same key different payload',a.call('create',prodQuery,{...body,spec:'1 L'},key),'Pub.Conflict')
  await bad('code unique',a.call('create',prodQuery,body),'Pub.Duplicate')
  await bad('no key',a.call('create',prodQuery,body,''),'Pub.Request')
  const selected=await good('leading zeros',a.call('detail',{kind:'product',id:pid}))
  check('string ID, org unit, revision',selected.code===product && selected.unitId===uid && selected.revision===4 && selected.enabled)
  const options=await good('options search',a.call('options',{kind:'product',keyword:suffix}))
  check('two different specifications',options.total===2 && new Set(options.items.map(v=>v.spec)).size===2)
  for(const [action,kind,keyword,ids] of [
    ['page','product','饮品',[pid,pid2]],
    ['options','product','× 6',[pid]],
    ['options','unit','样例箱',[uid]],
    ['page','product','未匹配的规格',[]]
  ]){
    const {j,summary}=await a.call(action,{kind,keyword})
    check('unicode '+action+' '+kind+' '+keyword,summary.http===200 && j.success===true &&
      j.data.total===ids.length && j.data.items.length===ids.length && ids.every(id=>j.data.items.some(x=>x.id===id)),summary)
  }
  const page=await good('pagination',a.call('page',{kind:'product',keyword:suffix,page:2,size:1}))
  check('distinct page',page.total===2 && page.items.length===1 && page.items[0].id===pid)
  await bad('invalid query',a.call('options',{kind:'unit',size:101}),'Pub.Query')
  await bad('invalid unit',a.call('create',prodQuery,{...body,code:'X'+suffix,unitId:'77172'}),'Pub.Unit')
  await bad('unit in use',a.call('disable',{kind:'unit',id:uid,revision:1}),'Pub.InUse')
  const concurrent=await Promise.all(['1 L','2 L'].map(spec=>a.call('edit',{kind:'product',id:pid2,revision:1},{...body,spec})))
  check('competing edits one stale',concurrent.filter(x=>x.j.success===true).length===1 && concurrent.filter(x=>x.j.code==='Pub.Stale').length===1)
  const b=await login('pubbeta')
  const bScope=await good('scope B',b.call('scope'))
  check('different organizations',bScope.orgName==='样例乙厂' && bScope.orgId!==scope.j.data.orgId)
  await b.page.goto(list)
  await b.page.locator('.catalog .org').waitFor()
  await shot(b.page,'04-other-org')
  for (const action of ['page','options']){
    const data=await good('B excludes A '+action,b.call(action,{kind:'product',keyword:suffix}))
    check('no leakage in '+action,data.total===0 && !data.items.length)
  }
  await bad('foreign detail',b.call('detail',{kind:'product',id:pid}),'Pub.Missing')
  await bad('foreign write',b.call('disable',{kind:'product',id:pid,revision:4}),'Pub.Stale')
  await bad('foreign unit',b.call('create',prodQuery,body),'Pub.Unit')
  await bad('forged org',b.call('options',{kind:'product',orgId:scope.j.data.orgId}),'Pub.Scope',403)
  const unitB=await good('same code in separate org',b.call('create',unitQuery,{code:unit,name:'样例件',spec:'',unitId:null}))
  const unitEdit={code:unit,name:'样例计量件',spec:'',unitId:null}
  await good('edit unit',b.call('edit',{kind:'unit',id:unitB,revision:1},unitEdit))
  const detailB=await good('unit detail',b.call('detail',{kind:'unit',id:unitB}))
  check('same code independent names',detailB.name==='样例计量件' && detailB.revision===2)
  await good('disable unit',b.call('disable',{kind:'unit',id:unitB,revision:2}))
  await bad('disabled unit',b.call('create',prodQuery,{...body,unitId:unitB}),'Pub.Unit')
  const inactive=await good('disabled hidden',b.call('options',{kind:'unit',keyword:suffix}))
  check('no disabled results',inactive.total===0)
  await good('enable unit',b.call('enable',{kind:'unit',id:unitB,revision:3}))
  const v=await login('pubview')
  await v.page.goto(list)
  await v.page.locator('.catalog .org').waitFor()
  check('reader UI',(await v.page.locator('.catalog').innerText()).includes(product) && await v.page.locator('.catalog').getByText('新增商品').count()===0)
  await shot(v.page,'05-reader')
  const n=await login('pubnone')
  await n.page.goto(list)
  await n.page.waitForLoadState('networkidle')
  check('ungranted route',await n.page.locator('.catalog').count()===0)
  const denied=await n.call('page',prodQuery)
  const deniedWrite=await v.call('create',prodQuery,body)
  await bad('reader cannot create',deniedWrite,'P0.Forbidden',403)
  await bad('no function grant',denied,'P0.Forbidden',403)
  const ungranted=await n.call('options',prodQuery)
  await bad('ungranted dropdown',ungranted,'P0.Forbidden',403)
  const anon=await p.request.get(origin+prefix+'scope')
  const anonBody=await anon.json()
  check('anonymous denied',anon.status()===401&&!anonBody.success&&anonBody.code==='P0.Unauthorized'&&!!anonBody.traceId&&anonBody.traceId===anon.headers()['x-trace-id'],{http:anon.status(),code:anonBody.code})
  const vid='726122930120003',oid='726122930110001'
  const role='update base_role set DataScope='
  const where=' where Id='+vid
  const viewScope=await good('reader binds original organization',v.call('scope'))
  assert.equal(viewScope.orgId,A)
  const before=await good('read session primed',v.call('options',{...prodQuery,keyword:suffix}))
  check('reader sees A',before.total===2)
  try {
    sql(role+'4'+where)
    const self=await good('self only',v.call('options',{...prodQuery,keyword:suffix}))
    check('self has no rows',self.total===0)
    sql(role+'5'+where)
    await bad('empty custom scope old session',v.call('options',prodQuery),'Pub.Scope',403)
    sql(role+'3'+where)
    sql('update base_org set Enabled=0 where Id='+oid)
    await bad('disabled org old session',v.call('options',prodQuery),'Pub.Scope',403)
    sql('update base_org set Enabled=1 where Id='+oid)
    sql('update base_user set Enabled=0'+where)
    await bad('disabled user old session',v.call('options',prodQuery),'Pub.Scope',403)
    sql('update base_user set Enabled=1'+where)
    await good('authorization restored',v.call('options',prodQuery))
    sql('update base_role set IsDeleted=1'+where)
    for (const action of ['scope','page','options','detail'])
      await bad('revoked cached session '+action,v.call(action,{kind:'product',id:pid}),'Pub.Scope',403)
    await v.page.locator('.catalog').getByText('查询',{exact:true}).click()
    await v.page.locator('.catalog .el-alert').waitFor()
    check('revoked page clears old data',!(await v.page.locator('.catalog').innerText()).includes(product))
    await shot(v.page,'06-revoked')
  } finally {
    sql('update base_role set DataScope=3,IsDeleted=0'+where+';update base_user set Enabled=1'+where+';update base_org set Enabled=1 where Id='+oid)
  }
  await good('reader restored same session',v.call('page',prodQuery))
  const bid='726122930120002'
  try{
    sql('update base_role_permission set PermissionId=726122930100099 where RoleId='+bid+' and PermissionId=726122930100024')
    await bad('revoked write old session',b.call('create',unitQuery,{code:'W'+suffix,name:'样例件',spec:'',unitId:null}),'Pub.Scope',403)
  } finally {
    sql('update base_role_permission set PermissionId=726122930100024 where RoleId='+bid+' and PermissionId=726122930100099')
  }
  // Each race is proven with both HTTP writers queued on the same MySQL unit row.
  stage='controlled disable-first contention'
  const disable=revision=>b.call('disable',{kind:'unit',id:unitB,revision})
  const create=()=>b.call('create',prodQuery,{...body,unitId:unitB})
  const {responses:race,...firstLocks}=await contend(trial,sql,unitB,()=>disable(4),create)
  check('unit disable vs active product serialized',race[0].j.success && race[0].j.data===unitB &&
    race[1].j.success===false && race[1].j.code==='Pub.Unit' && race[1].summary.trace,
    {...firstLocks,winner:'disable',refused:race[1].j.code})
  const first=ledger.reconcile('disable first',4)
  check('disable first four rows and twelve receipts',first.events===12 && first.replays===1)
  await good('reset enabled unit with new audited command',b.call('enable',{kind:'unit',id:unitB,revision:5}))
  stage='controlled product-first contention'
  const {responses:other,...secondLocks}=await contend(trial,sql,unitB,create,()=>disable(6))
  const fifth=other[0].j.data
  check('product first denies unit disable',other[0].j.success && /^[1-9]\d*$/.test(fifth) &&
    other[1].j.success===false && other[1].j.code==='Pub.InUse' && other[1].summary.trace,
    {...secondLocks,winner:'create',refused:other[1].j.code})
  const extra=await good('fifth product detail',b.call('detail',{kind:'product',id:fifth}))
  check('fifth product and receipt in B only',extra.unitId===unitB&&extra.code===prod2&&extra.revision===1&&extra.enabled &&
    sql("select count(*) from pub_catalog_item i join pub_catalog_audit a on i.Id=a.ItemId and i.SubjectId=a.SubjectId and i.OrgId=a.OrgId and i.Kind=a.Kind and i.Revision=a.Revision where i.Id="+fifth+" and i.OrgId="+B+" and a.Operation='create' and i.Kind='product'")==='1')
  const details=ledger.reconcile('product first',5)
  check('raw rows reconcile to receipts',details.records===5&&details.events===14 && details.events===details.revisions,details)
  assert.ok([pid,pid2].every(x=>/^[1-9][0-9]*$/.test(x)))
  const status=sql("select sum(Enabled+0),count(distinct Spec),sum(Revision) from pub_catalog_item where Id in ("+pid+","+pid2+")").split('\t').map(Number)
  check('both A products enabled distinct specifications',status.join(',')==='2,2,6',{active:status[0],specifications:status[1],revisions:status[2]})
  await drift(a,ui,dialog,enter,fill,product,pid,uid,suffix,good,bad)
  const final=ledger.reconcile('after organization and lost-response tests',6)
  check('all accepted versions and replay counts',final.replays===3 && final.events===17,final)
  check('audit no duplicate revisions',sql('select count(*) from (select ItemId,Revision from pub_catalog_audit group by ItemId,Revision having count(*)>1) conflicts')==='0')
  check('no broken active unit or foreign reference',sql("select count(*) from pub_catalog_item i left join pub_catalog_item u on u.Id=i.UnitId and u.OrgId=i.OrgId and u.SubjectId=i.SubjectId and u.Kind='unit' and u.Enabled=1 where i.Kind='product' and i.Enabled=1 and u.Id is null")==='0')
  check('ungranted principals no receipts',sql('select count(*) from pub_catalog_audit where ActorId in (726122930120003,726122930120004)')==='0')
  const logs=sql("select count(*),sum(coalesce(length(Params),0)),sum(coalesce(length(Result),0)) from admincore_host_log.base_operation_log where ApiPath like '%/catalog/%'").split('\t').map(Number)
  const counters=sql("select sum(Status+0=1),sum(Status+0=0 and StatusCode=200),sum(Status+0=0 and StatusCode=403),count(distinct ApiPath) from admincore_host_log.base_operation_log where ApiPath like '%/catalog/%'").split('\t').map(Number)
  check('success, exception and revoked operation metadata',counters.every(n=>n>0)&&counters[3]===8,
    {success:counters[0],businessError:counters[1],denied:counters[2],paths:counters[3]})
  const logins=Number(sql('select count(*) from admincore_host_log.base_login_log'))
  check('login log persisted',logins>=4,{logins})
  check('operation logs without bodies',logs[0]>0 && logs[1]===0 && logs[2]===0,{operations:logs[0],requestBytes:logs[1],responseBytes:logs[2]})
}
main().catch(e=>{console.error('FAIL',stage,e.name,(e.stack||'').split('\n').filter(x=>x.includes('pub01-browser.cjs')||x.includes('pub01-ledger.cjs')).slice(0,2));process.exitCode=1}).finally(async()=>{await browser?.close()})
