'use strict'
const fs = require('node:fs')
const path = require('node:path')
const { randomUUID } = require('node:crypto')
const { execFileSync } = require('node:child_process')
const { chromium } = require('playwright-core')
const lab = path.resolve('../Lab')
const p = JSON.parse(fs.readFileSync(path.join(lab,'proof.json'),'utf8'))
if (!/^ct[0-9a-f]{32}$/.test(p.project)) throw Error('Proof')
const web='http://127.0.0.1:'+p.web, api='http://127.0.0.1:'+p.api
const prefix='/api/admin/code-trace/'
const mode=process.argv[2]
const out=path.resolve('output/playwright')
fs.mkdirSync(out,{recursive:true})
let step='boot', last='', count=0
const checks=[]
function check(name,ok){
  step=name
  if (!ok) throw Error('Assertion')
  count++
  checks.push(name)
  console.log('PASS',name)
}
const control = action => execFileSync('pwsh',['-NoProfile','-File','tools/CodeTrace/Lab.ps1',action],{stdio:'pipe',windowsHide:true})
async function shot(page,name) {
  await page.screenshot({path:path.join(out,name+'.png'), animations:'disabled',
    mask:[page.locator('.layout-navbars, .layout-header, .el-header, .layout-logo, .layout-navbars-breadcrumb-user')], maskColor:'#f1f4f8'})
}
async function signIn(browser,role) {
  const context=await browser.newContext({viewport:{width:1680,height:1120},locale:'zh-CN',serviceWorkers:'block'})
  await context.route('**/*', route=>[web,api].includes(new URL(route.request().url()).origin)?route.continue():route.abort())
  const page=await context.newPage()
  page.setDefaultTimeout(18000)
  let auth
  page.on('request',req=>{
    const url=new URL(req.url())
    if(url.origin===api && req.headers().authorization) auth=req.headers().authorization
    if(url.pathname.startsWith(prefix) && url.search) throw Error('CT.Query')
  })
  page.on('response',async res=>{
    const url=new URL(res.url())
    if(url.origin===api && res.request().method()!=='OPTIONS'){
      const obj=await res.json().catch(()=>({}))
      last=(url.pathname.startsWith(prefix)?url.pathname.slice(prefix.length):'platform')+' '+res.status()+' '+String(obj.code||'').replace(/[^a-zA-Z0-9.]/g,'').slice(0,28)
      if(res.status()>=400 || obj.success===false) console.log('response',last)
    }
  })
  page.on('pageerror',e=>console.log('Page script error',e.name))
  step='login'
  await page.goto(web)
  await page.getByPlaceholder('请输入账号').first().fill('ct'+role)
  await page.getByPlaceholder('请输入密码').first().fill(fs.readFileSync(path.join(lab,p.project,'ct'+role),'utf8').trim())
  await page.locator('.login-content-submit:visible').first().click()
  await page.waitForFunction(()=>!location.href.includes('login'))
  await page.locator('.layout-container, .layout-main, .el-aside').first().waitFor({state:'attached'})
  if(!auth) throw Error('Session')
  const call=async(action,body={},key=randomUUID())=>{
    const res=await context.request.post(api+prefix+action,{headers:{Authorization:auth,'Idempotency-Key':key},data:body,maxRedirects:0})
    const obj=await res.json().catch(()=>({}))
    last=action+' '+res.status()+' '+String(obj.code||'').replace(/[^a-zA-Z0-9.]/g,'').slice(0,28)
    if (!obj.success) console.log('response',last)
    return {...obj,http:res.status(),trace:res.headers()['x-trace-id']}
  }
  console.log('authenticated')
  return {page,call}
}

async function main(){
  const browser=await chromium.launch({channel:'chrome',headless:true,args:['--disable-background-networking','--disable-component-update']})
  try{
    const roles=mode==='Check'?['alpha','beta','gamma','other','reader']:['alpha','beta','gamma']
    const sessions={}
    for(const role of roles) sessions[role]=await signIn(browser,role)
    const params=Object.fromEntries(roles.map(name=>[name,sessions[name][mode==='Check'?'call':'page']]))
    const scope=await sessions.alpha.call('scope')
    check('登录后按原组织授权',scope.success && scope.data.actions.includes('Resolve'))
    const anon=await sessions.alpha.page.context().request.post(api+prefix+'scope',{data:{}})
    check('无身份禁止调用',anon.status()===401 || anon.status()===403)
    const result=await require(mode==='Check'?'./api.cjs':'./pages.cjs')({...params,control,check,web,api,shot})
    if(result) console.log('Case flow completed')
    if (mode==='Check') {
      const sample=await sessions.alpha.call('identify',{expectedOrgId:'73031001',scene:'M03',
        rawCode:['00','Cap','-17'].join(''),occurredAt:'2025-06-01T00:00:00Z'})
      check('合成契约样例',sample.data.evidenceRef==='TEST-REF-01' && sample.data.batchId==='OLD-01')
      fs.writeFileSync(path.join(out,'A03-sample.json'),JSON.stringify({
        input:{expectedOrgId:'73031001',scene:'M03',rawCode:'[REDACTED]',occurredAt:'2025-06-01T00:00:00Z'},
        upstream:{subjectId:'A',productCode:'00017',batchId:'OLD-01'},output:sample.data},null,2))
    }
    fs.writeFileSync(path.join(out,mode+'.json'),JSON.stringify({count,checks},null,2))
    console.log('TOTAL',count)
  } finally { await browser.close() }
}
main().catch(e=>{
  console.error('FAILED',step,last,e.name,e.message.startsWith('PC 校验中断')?e.message:'',String(e.stack).split('\n').filter(t=>t.includes('.cjs:')).map(t=>t.match(/\.cjs:\d+/)?.[0]).join(' '))
  process.exitCode=1
})
