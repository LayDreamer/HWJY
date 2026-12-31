// Browser acceptance against the dedicated lab only. No saved cookies or credentials.
const { chromium } = require('playwright-core')
const fs = require('node:fs')
const path = require('node:path')
const assert = require('node:assert/strict')
const r1 = process.env.HWJY_G1_LAB_SLOT === 'r1'
const isolated = process.env.HWJY_G1_LAB_SLOT === 'isolated'
const web = 'http://127.0.0.1:' + (process.env.HWJY_G1_WEB_PORT || (r1 ? 18501 : isolated ? 18491 : 18481))
const api = 'http://127.0.0.1:' + (process.env.HWJY_G1_API_PORT || (r1 ? 18502 : isolated ? 18492 : 18482))
const lab = process.env.HWJY_G1_ROOT ? path.resolve(process.env.HWJY_G1_ROOT, 'lab') : path.resolve(__dirname, r1 ? '../../../Runtime/G103-R1/lab' : '../../../Runtime/G1-02/lab')
const output = path.resolve(lab, 'browser-' + require('node:crypto').randomUUID())
let step = 'setup'
const progress = value => { step = value; console.log(value) }

async function signIn(browser, name) {
  const context = await browser.newContext({ viewport: { width: 1632, height: 1030 }, serviceWorkers: 'block', locale: 'zh-CN' })
  await context.route('**/*', route => {
    if ([web, api].includes(new URL(route.request().url()).origin)) return route.continue()
    return route.abort()
  })
  const page = await context.newPage()
  page.setDefaultTimeout(20000)
  let header
  page.on('request', req => {
    const url = new URL(req.url())
    if (url.origin === api && req.headers().authorization) header = req.headers().authorization
  })
  page.on('response', async res => {
    if (process.argv.includes('--inspect') && new URL(res.url()).origin === api) {
      const json = await res.json().catch(() => ({}))
      console.log('API', res.status(), new URL(res.url()).pathname, json.success, String(json.code || '').slice(0,25))
    }
  })
  await page.goto(web)
  progress('login ' + name)
  await page.getByPlaceholder('请输入账号').first().fill(name)
  await page.getByPlaceholder('请输入密码').first().fill(fs.readFileSync(path.join(lab, name + '.key'), 'utf8').trim())
  await page.locator('.login-content-submit:visible').first().click()
  await page.locator('.login-content-submit:visible').waitFor({ state: 'hidden' })
  await page.waitForFunction(() => !location.href.includes('login'))
  await page.locator('.layout-container, .layout-navbars, .layout-main, .el-aside').first().waitFor({ state: 'attached' })
  if (!header) throw Error('session')
  const call = async (name, params, post) => {
    const headers = { Authorization: header }
    if (post) headers['Idempotency-Key'] = require('node:crypto').randomUUID()
    const url = api + '/api/admin/nanda/' + name
    const res = (post || name === 'trace') ? await context.request.post(url, { headers, data: params }) : await context.request.get(url, { headers, params })
    const json = await res.json().catch(() => ({}))
    if (process.argv.includes('--inspect')) console.log('HTTP', name, res.status(), json.success, String(json.code || '').slice(0,25), json.data?.total)
    return { json, trace: json.traceId || res.headers()['x-trace-id'], status: res.status(), cache: res.headers()['cache-control'] }
  }
  return { context, page, call }
}
const link = name => web + '/platform/system/g1-' + name
async function ready(page,name) {
  progress('navigate ' + name)
  await page.goto(link(name))
  await page.locator('.g1-panel').first().waitFor()
  await page.locator('.g1-panel .el-loading-mask').first().waitFor({state:'hidden'})
}
async function shot(page, name) {
  await page.evaluate(() => document.fonts.ready)
  await page.waitForTimeout(530)
  await page.screenshot({ path: path.join(output, name + '.png'), animations: 'disabled' })
}

async function revoked(check) {
  const worker = require('node:child_process').spawn('pwsh', ['-NoProfile', '-File', path.join(__dirname, 'RevokeLabScope.ps1')],
    { windowsHide: true, stdio: ['pipe','pipe','ignore'] })
  let events = ''
  const done = new Promise(resolve => worker.on('close', resolve))
  const ready = new Promise((resolve,reject) => {
    worker.on('error', reject)
    worker.on('close', () => reject(new Error('scope helper closed')))
    worker.stdout.on('data', bytes => {
      events += bytes.toString('utf8')
      if (events.includes('LAB_REVOKED')) resolve()
    })
  })
  try {
    await ready
    await check()
  } finally {
    worker.stdin.end('restore\n')
    assert.equal(await done, 0)
    assert.ok(events.includes('LAB_RESTORED'))
  }
}

function data(reply) {
  assert.equal(reply.status, 200)
  assert.equal(reply.json.success, true)
  assert.ok(reply.json.data != null)
  return reply.json.data
}
function denied(reply) {
  console.log('HTTP denied',reply.status,reply.json.success,String(reply.json.code||'').slice(0,25))
  assert.ok(reply.status === 403 || (reply.json.success === false && reply.json.code === 'G1.Scope'))
  assert.ok(reply.json.data == null)
}
const button = (where,name) => where.getByRole('button',{ name, exact:true }).first()
const drawer = page => page.locator('.el-drawer:visible').last()
async function menu(page, name) {
  const item = page.locator('.el-menu-item').filter({hasText:name}).first()
  if (!(await item.isVisible())) await page.locator('.el-sub-menu__title').filter({hasText:'系统管理'}).first().click()
  await item.click()
  await page.locator('.g1-head h2').filter({hasText:name}).first().waitFor()
  await page.locator('.g1-panel .el-loading-mask').first().waitFor({state:'hidden'})
}
async function writeThroughPage(browser, operator, reviewer, original, detail, issue) {
  const {page,call} = operator
  const id = original.unifiedId
  const target = detail.sources.find(s=>s.source==='activity')
  const request = async (p, where, label, name) => {
    const response = p.waitForResponse(res => res.url()===api+'/api/admin/nanda/'+name && res.request().method()==='POST')
    await button(where,label).click()
    const reply = await response
    return {status: reply.status(),json: await reply.json()}
  }
  const record = async (where,name) => {
    await where.screenshot({path:path.join(output,name+'.png'), animations:'disabled',
      mask:[where.locator('.el-select, .el-descriptions__content, .el-table__body-wrapper, .el-form-item:nth-child(-n+2) .el-form-item__content')],
      maskColor:'#42526b'})
  }
  for (const action of ['绑定','解绑','重新绑定']) {
    progress('UI '+action)
    await ready(page,'unified')
    const row = page.locator('.g1-panel .el-table__row').filter({hasText:detail.product.code}).first()
    const unbind = action==='解绑'
    if (unbind) {
      await button(row,'映射详情').click()
      await button(drawer(page),'解除测试映射').click()
    } else {
      await button(row,'映射').click()
    }
    const dialog=page.locator('.el-dialog:visible').last()
    if(!unbind){
      for(const [index,src] of [original,target].entries()){
        const select=dialog.locator('.el-select').nth(index)
        await select.click()
        await select.locator('input').first().fill(src.sourceId)
        await page.locator('.el-select-dropdown__item:visible').filter({hasText:'#'+src.sourceId+' ·'}).first().click()
      }
    }
    await dialog.locator('input[placeholder*="本机核验依据"]').fill('R2 页面联验 '+action)
    await dialog.locator('.el-checkbox').click()
    await record(dialog,'ui-'+action)
    const result=data(await request(page,dialog,unbind?'确认解除':'确认映射','change'))
    assert.equal(result.productId,id)
    assert.ok(!result.recoveryPending)
    const check=data(await call('detail',{id}))
    assert.equal(check.product.revision,result.version)
    assert.equal(check.sources.length,unbind?0:2)
    console.log('UI mapping',action,'V'+result.version,'active='+check.sources.length)
  }
  async function focus(p) {
    await ready(p,'products')
    await button(p.locator('.g1-panel'),'核查单').click()
    const row=drawer(p).locator('.el-table__row').filter({has: p.getByText(issue.id,{exact:true})}).first()
    await button(row,'查看核查').click()
    await drawer(p).getByText('实际观察行').waitFor()
    assert.ok((await drawer(p).innerText()).includes('#'+issue.id+' '))
    return drawer(p)
  }
  const current=async()=>data(await call('issue',{source:'product',id:issue.id}))
  assert.equal((await current()).state,'Pending')
  progress('UI issue '+issue.id+' Pending')
  const box=await focus(page)
  await box.locator('textarea').fill('R2 复验办理依据')
  await revoked(async()=>{
    denied(await request(page,box,'提交处理记录','resolve'))
    await box.locator('.el-alert--error').waitFor()
    await record(box,'ui-revoked')
  })
  assert.equal((await current()).state,'Pending')
  data(await request(page,box,'提交处理记录','resolve'))
  await button(box,'确认复核').waitFor()
  await record(box,'ui-handled')
  assert.equal((await current()).state,'Handled')
  await box.locator('textarea').fill('R2 同人复核拒绝')
  const refusal=await request(page,box,'确认复核','resolve')
  assert.equal(refusal.json.code,'G1.Stale')
  await box.locator('.el-alert--error').waitFor()
  await record(box,'ui-self')
  assert.equal((await current()).state,'Handled')
  const second=await focus(reviewer.page)
  await second.locator('textarea').fill('R2 异人复核依据')
  data(await request(reviewer.page,second,'确认复核','resolve'))
  await second.getByText('复核人 / 依据').waitFor()
  await record(second,'ui-reviewed')
  const final=await current()
  assert.ok(final.state==='Reviewed' && final.handler && final.reviewer && final.handler!==final.reviewer)
  console.log('UI issue',issue.id,'Pending -> revoked 403 Pending -> Handled -> self rejected Handled -> Reviewed distinct users')
}

async function verify(browser) {
  const {call, page} = await signIn(browser, 'operator')
  progress('T54 operator HTTP data scope and full product reconciliation')
  const params = {source:'product'}
  const items = []
  for (let p = 1; p <= 3; ++p) {
    const reply = await call('products', { ...params, page:p, size:100 })
    const part = data(reply)
    assert.equal(part.total,293)
    assert.match(reply.cache || '',/no-store/)
    items.push(...part.items)
  }
  const group = key => {
    const result = new Map()
    for(const row of items) {
      const name = key(row)
      if (!result.has(name)) result.set(name,[])
      result.get(name).push(row)
    }
    return [...result.values()]
  }
  const count = fn => items.filter(fn).length
  const duplicates = group(x=>x.name).filter(g=>g.length>1)
  const similar = group(x=>JSON.stringify([x.name,x.rate,x.pure])).filter(g=>g.length>1)
  const metrics = [items.length,group(x=>x.sourceId).length,group(x=>x.code).length,group(x=>x.name).length,
    count(x=>x.deleted==='0'),count(x=>x.deleted==='1'),count(x=>x.checked==='1'),count(x=>x.category==='0'),
    group(x=>x.updated).length,count(x=>x.updated<'2023-01-15'),count(x=>x.code.startsWith('0')),count(x=>x.code.endsWith('.')),
    count(x=>x.spec==null),count(x=>x.spec===''),count(x=>x.packLevel==null),count(x=>x.packLevel===''),
    duplicates.length,duplicates.flat().length,duplicates.filter(g=>new Set(g.map(x=>x.rate)).size>1).length,similar.length,similar.flat().length]
  assert.deepEqual(metrics,[293,293,293,222,290,3,11,60,162,200,97,1,183,110,183,110,57,128,53,3,6])
  const times = items.map(x=>x.updated).sort()
  assert.equal(times.at(0),'2019-08-02 11:59:37')
  assert.equal(times.at(-1),'2026-10-15 10:48:35')
  assert.equal(count(x=>!!x.unifiedId),1)
  assert.ok(items.every(x=>typeof x.sourceId==='string' && typeof x.observation==='string' && typeof x.code==='string'))
  console.log('HTTP metrics',metrics.join('/'),times.at(0),times.at(-1),'mapped=1')
  const original = items.find(x=>x.unifiedId)
  const productRef = {source:'product',id:original.sourceId}
  const rawRef = {source:'product',version:original.version,observation:original.observation}
  const raw = data(await call('raw',rawRef))
  assert.equal(raw.length,13)
  assert.ok(raw.find(x=>x.name==='product_id' && x.state==='SQL NULL'))
  const detail = data(await call('detail',{id:original.unifiedId}))
  assert.equal(detail.sources.length,2)
  assert.equal(detail.outbound.length,1)
  const trace = data(await call('trace',{activity:'15'}))
  assert.deepEqual(['companies','heads','lines','links','quantity','boxes','units','slots','scans','candidates','both'].map(k=>trace.summary[k]), [1,1,1,1,4,1,4,4,2,2,2])
  assert.equal(Object.keys(trace.items[0].inputs).length,10)
  assert.equal(trace.items[0].unifiedId,original.unifiedId)
  console.log('HTTP M0=1/1/1/1 quantity=4 boxes=1 units=4 slots=4 scans=2 candidates=2 both=2')
  const issues = data(await call('issues',{source:'product',version:original.version})).items
  assert.equal(issues.length,8)
  const issue = data(await call('issue',{source:'product',id:issues[0].id}))
  assert.equal(issue.observation,issues[0].observation)
  const batch = data(await call('runs',params)).items.find(row=>row.state==='Published' && row.published===293)
  const run = data(await call('run',{...params,id:batch.id}))
  assert.deepEqual(run.batches.filter(b=>b.state==='Published').map(b=>b.rows),[100,100,93])
  progress('T50 real menu and batch details')
  await menu(page,'采集任务管理')
  await page.locator('.g1-panel .el-table__row').first().waitFor()
  await shot(page,'runs')
  await button(page,'批次与版本').click()
  await drawer(page).getByText('本轮完整发布组合').waitFor()
  await drawer(page).getByText('93',{exact:true}).first().waitFor()
  await shot(page,'batch')
  await page.keyboard.press('Escape')
  await drawer(page).waitFor({state:'hidden'})
  await page.locator('.g1-head').getByText('活动来源',{exact:true}).click()
  await page.locator('.g1-panel .el-table__row').filter({hasText:'CodeRelation'}).first().waitFor()
  progress('T51 product list, pagination, filters, raw permission and issues')
  await menu(page,'南大来源商品')
  const panel = page.locator('.g1-panel')
  await panel.getByText('共 293 条').first().waitFor()
  await shot(page,'products')
  await panel.locator('.el-pagination .btn-next').click()
  await panel.getByText(items[20].sourceId,{exact:true}).first().waitFor()
  await page.getByPlaceholder('来源分类 ID').fill('0')
  await button(panel,'查询').click()
  await panel.getByText('共 60 条').first().waitFor()
  await button(panel,'重置').click()
  await panel.getByText('共 293 条').first().waitFor()
  await page.getByPlaceholder('商品编码、名称或 ID').fill(original.code)
  await button(panel,'查询').click()
  await panel.getByText(original.sourceId,{exact:true}).first().waitFor()
  await button(panel,'详情').click()
  await button(drawer(page),'原始字段').waitFor()
  await shot(page,'product-detail')
  await button(drawer(page),'原始字段').click()
  await drawer(page).getByText('product_id',{exact:true}).waitFor()
  await page.keyboard.press('Escape')
  await page.locator('.el-drawer:visible').filter({hasText:'来源观察行 · 字段核验'}).first().waitFor({state:'hidden'})
  await page.keyboard.press('Escape')
  await drawer(page).waitFor({state:'hidden'})
  await button(panel,'核查单').click()
  await button(drawer(page),'查看核查').click()
  await drawer(page).getByText('实际观察行').waitFor()
  await shot(page,'issue')
  await ready(page,'products')
  progress('T52 current mappings, history and cross-source navigation')
  await menu(page,'统一商品管理')
  await panel.locator('.el-table__row').first().waitFor()
  await shot(page,'unified')
  await button(panel,'映射详情').click()
  await drawer(page).getByText('映射历史').waitFor()
  assert.equal(await drawer(page).getByText('来源详情',{exact:true}).count(),2)
  await shot(page,'mapping')
  await drawer(page).getByText(/查看业务追溯/).first().click()
  await page.waitForURL(link('trace')+'*')
  progress('T53 activity, packaging, event precision and empty result')
  await panel.locator('.child.matched').first().waitFor()
  assert.equal(await panel.locator('.child').count(),4)
  assert.equal(await panel.locator('.child.matched').count(),2)
  assert.equal(await panel.getByText('本次查询未命中',{exact:true}).count(),4)
  assert.ok((await panel.innerText()).includes('待核实到账及活动归属'))
  assert.ok((await panel.innerText()).includes('出库后 4 天'))
  await shot(page,'trace')
  await panel.locator('summary').click()
  assert.equal(await panel.locator('details .el-tag').count(),10)
  await panel.locator('summary').click()
  const probe = 'R2ExactBrowserMarker'
  const exact = page.getByPlaceholder('获准模拟码（精确）')
  await exact.fill(probe)
  const post = page.waitForRequest(r => r.url() === api+'/api/admin/nanda/trace' && r.method()==='POST' && r.postDataJSON()?.code===probe)
  await button(panel,'查询').click()
  const request = await post
  const response = await request.response()
  assert.equal((await response.json()).data.total,0)
  assert.ok(!page.url().includes(probe) && !request.url().includes(probe))
  console.log('UI exact code POST body, marker absent in request URL and browser address')
  await exact.fill('')
  await page.getByPlaceholder('活动 ID').fill('16')
  await button(panel,'查询').click()
  await panel.getByText('未找到符合条件的完整业务链路').waitFor()
  await button(panel,'重置').click()
  await panel.locator('.child.matched').first().waitFor()
  await panel.getByText(/当前统一商品/).click()
  await drawer(page).getByText('映射历史').waitFor()
  await button(drawer(page),'来源详情').click()
  await drawer(page).getByText('来源核查',{exact:true}).first().waitFor()
  progress('T55 / T57 reader and foreign organization')
  const reader = await signIn(browser,'reader')
  assert.equal(data(await reader.call('products',params)).total,293)
  data(await reader.call('product',productRef))
  denied(await reader.call('products',{source:'activity'}))
  denied(await reader.call('raw',rawRef))
  denied(await reader.call('unified',{}))
  denied(await reader.call('change',{expectedRevision:'0',action:'unbind',productKey:'-',activityKey:'-',code:'PROBE',name:'Probe',basis:'Lab'},true))
  await ready(reader.page,'products')
  await button(reader.page,'详情').click()
  await drawer(reader.page).getByText('来源核查').waitFor()
  assert.equal(await reader.page.getByText('原始字段',{exact:true}).count(),0)
  assert.equal(await reader.page.locator('.el-menu-item').filter({hasText:'南大业务追溯'}).count(),0)
  await shot(reader.page,'reader')
  const foreign = await signIn(browser,'foreignorg')
  denied(await foreign.call('products',params))
  denied(await foreign.call('detail',{id:original.unifiedId}))
  denied(await foreign.call('trace',{}))
  await ready(foreign.page,'products')
  await foreign.page.locator('.g1-panel .el-alert--error').waitFor()
  assert.equal(await foreign.page.locator('.g1-panel .el-table__row').count(),0)
  await shot(foreign.page,'denied')
  progress('T56 live revocation, previously open route, cached authorization and direct link')
  await ready(page,'products')
  await panel.getByText('共 293 条').first().waitFor()
  await revoked(async () => {
    denied(await call('products',params))
    denied(await call('product',productRef))
    denied(await call('raw',rawRef))
    await button(panel,'查询').click()
    await panel.locator('.el-alert--error').waitFor()
    assert.equal(await panel.locator('.el-table__row').count(),0)
    await shot(page,'revoked')
    await page.goto(link('products')+'?source=product&id='+original.sourceId)
    await page.locator('.g1-panel .el-alert--error').first().waitFor()
    assert.equal(await page.locator('.g1-panel .el-table__row').count(),0)
  })
  assert.equal(data(await call('products',params)).total,293)
  progress('T56 restored old session sees 293 rows')
  progress('Lab mapped pair through guarded change API')
  const pair = { productKey:original.sourceKey, activityKey:detail.sources.find(x=>x.source==='activity').sourceKey,
    code:detail.product.code,name:detail.product.name,basis:'G1-02 Lab 浏览器受控解除及恢复' }
  const base = data(await call('detail',{id:original.unifiedId}))
  const unbound = data(await call('change',{...pair,action:'unbind',expectedRevision:base.product.revision},true))
  try {
    const empty = data(await call('detail',{id:original.unifiedId}))
    assert.equal(empty.sources.length,0)
    assert.equal(empty.outbound.length,0)
    assert.ok(!data(await call('trace',{})).items[0].unifiedId)
  } finally {
    const restored = data(await call('change',{...pair,action:'bind',expectedRevision:unbound.version},true))
    assert.equal(restored.productId,original.unifiedId)
    assert.equal(data(await call('detail',{id:original.unifiedId})).sources.length,2)
    console.log('HTTP change 2 -> 0 -> 2. revision',restored.version)
  }
  const pending = issues.find(x=>x.state==='Pending')
  if(pending){
    progress('Lab issue handling and independent review')
    const reviewer = await signIn(browser,'reviewer')
    data(await call('resolve',{id:pending.id,action:'handle',evidence:'G1-02 Lab 来源记录已核对'},true))
    const review = {id:pending.id,action:'review',evidence:'G1-02 Lab 独立复核记录'}
    const refused = await call('resolve',review,true)
    assert.ok(refused.json.success===false && refused.json.code==='G1.Stale')
    data(await reviewer.call('resolve',review,true))
    const result=data(await call('issue',{source:'product',id:pending.id}))
    assert.ok(result.state==='Reviewed' && result.handler!==result.reviewer)
    console.log('HTTP resolve Pending -> Handled -> Reviewed, self review refused')
    const fresh = data(await call('issues',{source:'product',size:10})).items.find(i=>i.state==='Pending' && i.version===original.version)
    assert.ok(fresh,'New current Pending issue required')
    const current = data(await call('detail',{id:original.unifiedId}))
    data(await call('change',{...pair,action:'unbind',expectedRevision:current.product.revision},true))
    await writeThroughPage(browser,{page,call},reviewer,original,detail,fresh)
  } else assert.fail('Fresh Pending issue required')
  progress('PASS browser T50-T57,T64; scope restored and confirmed')
}
async function main() {
  assert.equal(process.env.HWJY_G1_LOCAL, 'lab')
  assert.equal(process.env.HWJY_G1_BROWSER, 'isolated-lab')
  fs.mkdirSync(output)
  const browser = await chromium.launch({ channel: 'chrome', headless: true, args: ['--disable-background-networking','--disable-component-update'] })
  try {
    if (process.argv.includes('--instance')) {
      const {call} = await signIn(browser, 'operator')
      const sample = data(await call('products', {source:'product',page:1,size:10}))
      assert.equal(sample.total,293)
      assert.equal(sample.items.length,10)
      const reply = data(await call('trace',{activity:'15'}))
      assert.ok(reply.items.length)
      console.log('PASS Chrome operator login, 293 products, trace', web, api)
    } else if(process.argv.includes('--sandbox')) {
      assert.equal(process.env.HWJY_G103,'isolated-v3')
      await require('./center.cjs')(browser,{signIn,shot,menu,button,progress,api,denied,data,revoked})
    } else await verify(browser)
  } finally { await browser.close() }
}
main().catch(error => {
  console.error('FAILED', step, error.name, /strict mode/.test(error.message) ? 'non-unique locator' : error.code || '', error.stack?.match(/center\.cjs:\d+:\d+/)?.[0] || error.stack?.match(/browser\.cjs:\d+:\d+/)?.[0] || '')
  process.exitCode = 1
})
