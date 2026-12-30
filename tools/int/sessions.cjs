// Two real login forms opened before either sign-in. No state is transferred across contexts.
const fs = require('node:fs')
const assert = require('node:assert/strict')
const { chromium } = require('playwright-core')
const { module: id, web, api, accounts } = JSON.parse(fs.readFileSync(0, 'utf8').replace(/^\uFEFF/, ''))
const profiles = {
  A03: ['ctalpha', 'ctbeta', '/platform/marketing/trace', 'code-trace', '.raw-field input', '刷新范围'],
  A04: ['maker', 'reviewer', '/platform/system/g1-unit-review', 'unit-review', '.ur-stats', '刷新'],
  A05: ['owner', 'finance', '/marketing/stocktake', 'stocktake', '.stocktake .metrics', '重新加载'],
  A06: ['owner', 'reviewer', '/platform/system/campaign-design', 'campaign-design', '.m02 .collections', '重新载入'],
}
const [first, second, path, endpoint, ready, reload] = profiles[id]
const evidence = {module:id, checks:[], closed:[], refreshTrigger:'local near-expiry metadata only'}
let phase = 'validate'
const check = (name, ok) => { phase = name; assert.ok(ok); evidence.checks.push(name) }
const menu = (p) => p.waitForResponse(r => r.url().startsWith(api+'/api/admin/auth/get-user-menus') && r.request().method() === 'GET')
async function login(p, name) {
  phase = 'form'
  await p.getByPlaceholder('请输入账号').first().fill(name)
  await p.getByPlaceholder('请输入密码').first().fill(accounts[name])
  const issued = menu(p)
  await p.locator('.login-content-submit:visible').first().click()
  const result = await (await issued).json()
  assert(result.success)
  await p.waitForURL(url => url.origin === web && !url.pathname.includes('login'))
  return result.data.map(x => x.path)
}
async function draft(p) {
  phase = 'draft'
  if (id === 'A04') {
    await p.getByTestId('batch').click()
    const choice = p.locator('.el-select-dropdown__item:visible').first()
    const selected = (await choice.innerText()).trim()
    await choice.click()
    await p.locator('.ur-stats').waitFor()
    return async () => (await p.getByTestId('batch').innerText()).includes(selected)
  }
  if (id === 'A05') await p.getByRole('button', { name:'新建任务', exact:true }).click()
  if (id === 'A06') await p.getByRole('button', { name:'新建模板', exact:true }).click()
  const field = id === 'A03' ? p.locator(ready) : p.getByPlaceholder(id === 'A05' ? 'TEST-REF-01' : '仅填写演示名称')
  await field.fill('LAB-001')
  return async () => (await field.inputValue()) === 'LAB-001'
}
async function run(browser, same) {
  const ctx = await browser.newContext({ locale:'zh-CN', serviceWorkers:'block', viewport:{width:1500,height:1024} })
  ctx.setDefaultTimeout(22000)
  try {
    await ctx.route('**/*', r => [web,api].includes(new URL(r.request().url()).origin) ? r.continue() : r.abort())
    const [p,q] = await Promise.all([ctx.newPage(),ctx.newPage()])
    await Promise.all([p.goto(web), q.goto(web)])
    await q.getByPlaceholder('请输入账号').first().waitFor()
    const paths = await login(p, first)
    check('authorized menu only', paths.includes(path) && Object.values(profiles).every(x => x[2] === path || !paths.includes(x[2])))
    phase = 'load page'
    await p.goto(web + path)
    await p.locator(ready).waitFor()
    const retained = await draft(p)
    if (same) {
      phase = 'near-expiry'
      // Advance only client refresh scheduling. Do not alter the credential, batch or server policy.
      await p.evaluate(() => {
        const key = Object.keys(localStorage).find(k => k.endsWith(':admin-token-info'))
        const info = JSON.parse(localStorage.getItem(key))
        if (!info?.loginBatch) throw Error('batch')
        window.__sameBatch = () => JSON.parse(localStorage.getItem(key))?.loginBatch === info.loginBatch
        info.accessTokenExpiresAt = new Date(Date.now()+1000).toISOString()
        localStorage.setItem(key,JSON.stringify(info))
      })
      const other = await ctx.newPage()
      const refresh = other.waitForResponse(r => r.url() === api+'/api/admin/auth/refresh' && r.request().method()==='POST')
      await other.goto(web+path)
      check('real renewal endpoint', (await (await refresh).json()).success)
      await other.locator(ready).waitFor()
      check('same batch draft retained', (await p.evaluate(() => window.__sameBatch())) && await retained())
      for(const [module, profile] of Object.entries(profiles)){
        if (module === id) continue
        phase = 'closed '+module
        const routes = menu(other)
        await other.goto(web+profile[2])
        assert((await (await routes).json()).success)
        await other.locator('.left-item-num').filter({hasText:'404'}).waitFor()
        assert.equal(await other.locator(profile[4]).count(),0)
        evidence.closed.push(module)
      }
      await other.close()
    }
    phase = 'switch'
    await login(q, same ? first : second)
    await p.locator(ready).waitFor({state:'hidden'})
    const calls=[]
    p.on('request', req => {if(req.url().startsWith(api+'/api/admin/'+endpoint+'/')) calls.push(1)})
    await p.getByRole('button',{name:reload,exact:true}).first().click()
    await p.waitForTimeout(450)
    check((same?'same-user new batch':'different user')+' blocks stale refresh', calls.length===0 && !(await p.locator(ready).isVisible()))
  } finally {await ctx.close()}
}
;(async () => {
  assert([api, web].every(url => /^http:\/\/127\.0\.0\.1:\d{4,5}$/.test(url)))
  const browser=await chromium.launch({channel:'chrome',headless:true,args:['--disable-background-networking','--disable-component-update']})
  evidence.chrome = browser.version()
  try {
    await run(browser,true)
    await run(browser,false)
    evidence.pass=true
    console.log('PASS', id, 'sessions')
  } finally { await browser.close() }
})().catch(e=>{
  process.exitCode=1
  evidence.failed={phase,error:e.name,line:e.stack?.match(/sessions\.cjs:(\d+)/)?.[1]}
  console.error('FAILED', id, evidence.failed)
}).finally(()=>{
  fs.mkdirSync('output/playwright',{recursive:true})
  fs.writeFileSync('output/playwright/'+id+'-sessions.json',JSON.stringify(evidence,null,2))
})
