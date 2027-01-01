const {chromium}=require('playwright-core'),fs=require('fs'),path=require('path')
const origin='http://127.0.0.1:19511',dir='../Runtime/Product/Stack/.pub01',proof=JSON.parse(fs.readFileSync(dir+'/identity.json','utf8').replace(/^\uFEFF/,''))
async function login(b,name='pubalpha'){
 const p=await b.newPage({viewport:{width:1600,height:940},locale:'zh-CN'})
 p.setDefaultTimeout(7500)
 await p.route('**/*',r=>new URL(r.request().url()).origin===origin?r.continue():r.abort())
 p.on('pageerror',e=>console.log('pageerror',e.name))

 await p.goto(origin)
 const i=p.locator('.login-content-form input:visible')
 await i.first().fill(name);await i.last().fill(fs.readFileSync(dir+'/'+proof.project+'/'+name,'utf8').trim())
 await p.locator('.login-content-submit:visible').first().click()
 await p.locator('.login-content-submit:visible').first().waitFor({state:'hidden'})
 await p.waitForLoadState('networkidle');return p
}
;(async()=>{const b=await chromium.launch({channel:'chrome',headless:true})
 try{const p=await login(b)
 let last,token,org
 p.on('request',r=>{if(r.url().startsWith(origin+'/api/')&&r.headers().authorization)token=r.headers().authorization})
 p.on('response',async r=>{if(r.url().includes('/catalog/ndpage'))last=(await r.json()).data;if(r.url().includes('/catalog/scope'))org=(await r.json()).data?.orgId})
 const nav=async s=>{await p.goto(origin+'/platform/nd/'+s);await p.waitForLoadState('networkidle');console.log(new URL(p.url()).pathname,'rows',await p.locator('.el-table__body tr').count(), 'nd',await p.locator('.nd').count(),'pick',await p.locator('.pick').count(), 'errors',await p.locator('.el-message--error').count())}
 const out=process.env.PROOF, check=(x,key)=>{if(!x)throw Error(key);console.log('PASS',key)}
 const wait=async()=>{await p.waitForLoadState('networkidle');await p.waitForTimeout(350)}
 const snap=async(name,more=[])=>{
   await wait()
   const mask=[p.locator('.layout-navbars-breadcrumb-user,.layout-navbars-breadcrumb-user-link,.raw,.user-name,.user-info,.el-avatar,.el-drawer h3:first-child,.el-drawer .el-collapse-item__content,.el-drawer tr:nth-child(2) .el-descriptions__content,.el-drawer tr:nth-child(3) .el-descriptions__content:nth-child(2),.pick .el-select,.pick tr:nth-child(odd) .el-descriptions__content:nth-child(2),.el-tooltip__popper,.el-popper.is-dark,.el-drawer .el-input__inner'),...more]
   await p.screenshot({path:path.join(out,name+'.png'),mask,style:'.private,.private * {color:transparent!important;background:#d7e0ea!important;text-shadow:none!important}',maskColor:'#d7e0ea',animations:'disabled'})
 }
 const click=async(name)=>{await p.getByText(name,{exact:true}).first().click();await wait()}
 const tab=async(name)=>{await p.getByRole('tab',{name,exact:true}).click();await wait()}
 await nav('access');await wait()
 check(await p.locator('.sources>div').count()===5,'five sources')
 await snap('access')
 await click('任务日志');await click('批次详情')
 check((await p.locator('.nd').innerText()).includes(last&&JSON.parse(last.run).job),'D01 run')
 await snap('monitor')
 await click('采集记录')
 const batch=JSON.parse(last.run),all=last.rows.map(s=>JSON.parse(s)),a=all.find(x=>x.state==='Adopted')
 check(last.total==batch.governed&&a&&a.item&&a.spec&&a.unit==='个','D02 persisted mapping')
 const fingerprint=require('crypto').createHash('sha256').update(JSON.stringify([batch.job,a.digest,a.item,a.revision,a.spec,a.unit])).digest('hex')
 console.log('trace fingerprint',fingerprint)
 await snap('products')
 await p.locator('.el-pagination .btn-next').click();await wait()
 check(!last.rows.map(x=>JSON.parse(x)).some(x=>x.id===a.id),'D05 second page')
 await p.locator('.el-pagination .btn-prev').click();await wait()
 const search=p.getByPlaceholder('商品名称或来源编码')
 for(const [v,key] of [[a.name,'D03 name'],[a.code,'D04 code']]){
  await search.fill(v);await search.press('Enter');await wait()
  check(last.rows.map(x=>JSON.parse(x)).some(x=>x.id===a.id),key)
 }
 await click('清空')
 const selectFilter=async(index,label)=>{
   await p.locator('.nd form .el-select').nth(index).click()
   await p.locator('.el-select-dropdown__item:visible').filter({hasText:label}).first().click()
   await click('查询')
 }
 await selectFilter(0,'南大')
 check(last.total===batch.governed,'D05 source')
 await selectFilter(1,'正常')
 check(last.total>0&&last.rows.every(x=>JSON.parse(x).raw.delete===0&&JSON.parse(x).raw.is_checked===1),'D05 active')
 await selectFilter(2,'待核与复核')
 check(last.total>0&&last.rows.every(x=>['Pending','Review'].includes(JSON.parse(x).state)),'D05 mapping')
 await selectFilter(3,'同名多条')
 check(last.total>0&&last.rows.every(x=>JSON.parse(x).flags.includes('同名多条')),'D05 issue')
 await click('清空')
 await tab('编码映射')
 await snap('mapping')
 await click('详情与映射')
 check(last.history.length>=1&&JSON.parse(last.rows[0]).digest===a.digest,'D06 D07 trace')
 await snap('detail',[p.locator('.el-drawer .el-descriptions__content').filter({hasText:a.code})])
 await p.keyboard.press('Escape');await wait()
 await tab('商品');await click('停用留档')
 check(last.rows.length>0&&last.rows.every(x=>JSON.parse(x).state==='Archived'&&!JSON.parse(x).item),'archive')
 await click('待核与复核');check(last.rows.every(x=>!JSON.parse(x).item),'pending')
 await click('详情与映射')
 check(await p.getByText('提交复核',{exact:true}).isVisible(),'D08 D09 form')
 await p.getByText('提交复核',{exact:true}).click()
 check(await p.getByText('请填写处理依据',{exact:true}).isVisible(),'D08 empty basis refused')
 await p.keyboard.press('Escape');await wait()
 await click('业务采用');check(last.total==batch.adopted,'adopted')
 const call=async(action,bound={},auth=token,body=null)=>{
 const resp=await p.request.fetch(origin+'/api/admin/catalog/'+action,{params:{expectedOrgId:org,...bound},method:body?'POST':'GET',
 headers:{...(auth?{authorization:auth}:{}),'Idempotency-Key':require('crypto').randomUUID()},...(body?{data:body}:{})})
 const v=await resp.json().catch(()=>({}));return {ok:v.success===true,data:v.data,status:resp.status(),code:v.code}}
 const allowed=await call('ndpage')
 check(allowed.ok,'authenticated')
 const anonymous=await call('ndpage',{},null)
 check(!anonymous.ok&&anonymous.status===401,'E01')
 check(!(await call('ndpage',{expectedOrgId:'999'})).ok,'E04')
 check(!(await call('ndsubmit',{expectedOrgId:'999'},token,{id:a.id,revision:a.revision,action:'hold',basis:'scope-check'})).ok,'E05')
 check(!(await call('ndreview',{},token,{id:a.id,revision:a.revision,action:'reject',basis:'read-only check'})).ok,'E03 review denied')
 const opts=await call('options',{kind:'product',size:100})
 check(opts.ok&&opts.data.total==batch.adopted,'only adopted')
 const standard=opts.data.items.find(x=>x.id===a.item)
 check(standard?.unitName===a.unit&&standard?.spec===a.spec&&standard?.name===a.name,'C10 catalog')
 await p.reload();await wait()
 check(await p.locator('.nd .el-table__body tr').count()>0,'D12 refresh')
 await click('盘点选品')
 const input=p.locator('.pick .el-select input').first()
 await input.click();await input.fill(standard.name);await wait()
 await p.locator('.el-select-dropdown__item:visible').filter({hasText:standard.name}).first().click();await wait()
 const text=await p.locator('.pick .el-descriptions').innerText()
 check([a.item,standard.name,a.spec,a.unit].every(x=>text.includes(x)),'D10 D11 id name spec unit')
 await snap('selection',[p.locator('.pick .el-descriptions__content').filter({hasText:standard.code})])
 for(const name of ['pubnone','pubbeta','pubview']){
   const q=await login(b,name)
   let auth
   q.on('request',r=>{if(r.url().startsWith(origin+'/api/')&&r.headers().authorization)auth=r.headers().authorization})
   await q.reload();await q.waitForLoadState('networkidle')
   check(!!auth,'signed in '+name)
   const result=await call('ndpage',{},auth)
   if(name==='pubview')check(result.ok,'reviewer scope')
   else {
     check(!result.ok,'E02/04 '+name)
     check(!(await call('options',{kind:'product'},auth)).ok,'E02/04 options '+name)
     check(await q.locator('aside').getByText('基础数据与治理',{exact:true}).count()===0,'E02 menu '+name)
   }
   await q.close()
 }
 console.log('PASS END')
 }finally{await b.close()}})().catch(e=>{console.log('STOP',e.name,/^[a-z0-9 /]+$/i.test(e.message)?e.message:'',e.stack.split('\n').filter(x=>x.includes('browser.cjs:')).slice(-2));process.exitCode=1})
