const assert = require('node:assert/strict')
module.exports = async function center(browser,{signIn,shot,menu,button,progress,api,denied,data,revoked}) {
  const operator=await signIn(browser,'operator')
  const {page}=operator
  const wait=async p=>{
    await p.locator('.nd .el-table').first().waitFor()
    await p.locator('.g1-panel .el-loading-mask').first().waitFor({state:'hidden'})
  }
  const tab=async(p,name)=>{
    progress('UI tab '+name)
    await p.getByRole('tab',{name,exact:true}).click()
    await wait(p)
  }
  const request=async(p,name,click)=>{
    const pending=p.waitForResponse(r=>r.url()===api+'/api/admin/nanda/'+name && r.request().method()==='POST')
    await click()
    const response=await pending
    const json=await response.json()
    progress('UI '+name+' '+response.status()+' '+json.success+' '+String(json.code||'').slice(0,25))
    data({status:response.status(),json})
    await wait(p)
    return json.data
  }
  const select=async(p,group,name)=>{
    progress('UI '+group+' '+name)
    await p.locator('.el-radio-button').filter({hasText:group}).click()
    await wait(p)
    await tab(p,'来源与对象')
    const row=p.locator('.el-table__row').filter({has:p.getByText(name,{exact:true})}).first()
    await request(p,'browse',()=>button(row,'查看记录').click())
    progress('UI wait fields '+name)
    await p.locator('.fields').first().waitFor()
  }
  const prompt=async(p,value)=>{
    const box=p.locator('.el-message-box:visible').last()
    await box.locator('input').fill(value)
    await box.locator('.el-button--primary').click()
  }
  const done=async(id)=>{
    await tab(page,'任务管理')
    for(let i=0;i<20;i++){
      const current=page.locator('.el-table__row').filter({has:page.getByText(id,{exact:true})}).first()
      const line=await current.innerText()
      if(line.includes('Done')) {progress('UI worker completed '+id);return}
      if(line.includes('Failed'))throw Error('worker')
      await page.waitForTimeout(900)
      await button(page,'刷新').click()
      await wait(page)
    }
    assert.fail('worker timeout')
  }
  await menu(page,'南大采集中心')
  await wait(page)
  await page.waitForTimeout(2200)
  await shot(page,'overview')
  await page.getByText(/接入检查与企业授权/).first().click()
  await page.locator('.contract').filter({hasText:'Company V'}).first().waitFor()
  await shot(page,'preflight')
  await page.getByText(/接入检查与企业授权/).first().click()
  assert.equal(await button(page,'复核映射').count(),0)
  const setting=page.locator('.nd .el-input-number input').first()
  const before=Number(await setting.inputValue())
  await setting.fill(String(before===64?51:64))
  await setting.blur()
  await request(page,'configure',()=>button(page,'保存配置').click())
  await done(await request(page,'dispatch',()=>button(page,'立即采集').click()))
  await shot(page,'tasks')
  await tab(page,'运行监控')
  await shot(page,'runs')
  await done(await request(page,'replay',()=>button(page,'核验').click()))
  await select(page,'企业与渠道','Product')
  await shot(page,'products')
  const chain=await request(page,'chain',()=>button(page,'版本追溯').click())
  assert.equal(Object.keys(chain.versions).length,6)
  assert.ok(chain.total>25)
  const nextChain=await request(page,'chain',()=>page.locator('.nd .btn-next:visible').first().click())
  assert.deepEqual(nextChain.versions,chain.versions)
  progress('Fixed chain two pages PASS')
  await shot(page,'fixed-chain')
  const preview=await request(page,'preview',()=>button(page,'预览重放').click())
  assert.equal(preview.added+preview.changed+preview.same,6)
  await shot(page,'preview')
  await request(page,'rebuild',()=>button(page,'确认重建投影').click())
  await page.getByPlaceholder('起始主键').fill('1')
  await page.getByPlaceholder('结束主键').fill('2')
  await done(await request(page,'backfill',()=>button(page,'按主键补采').click()))
  await select(page,'企业与渠道','Product')
  progress('UI download')
  const download=page.waitForEvent('download')
  await request(page,'export',()=>button(page,'导出脱敏结果').click())
  const file=await download
  const raw=require('node:fs').readFileSync(await file.path(),'utf8')
  assert.equal(raw.trim().split('\n').length,6)
  assert.ok(!/LAB-A|LAB-M/.test(raw))
  await file.delete()
  progress('UI export 6 rows')
  await request(page,'maintain',async()=>{
    await button(page,'映射').click()
    await prompt(page,'CHECK-01')
    await prompt(page,'TEST-01')
  })
  await tab(page,'质量与对账')
  await request(page,'handle',async()=>{
    await button(page,'办理').click()
    await prompt(page,'CHECK-02')
  })
  await shot(page,'quality')
  const reviewer=await signIn(browser,'reviewer')
  const p=reviewer.page
  await menu(p,'南大采集中心')
  await tab(p,'映射历史')
  assert.equal(await button(p,'立即采集').count(),0)
  denied(await reviewer.call('dispatch',{source:'master',action:'full'},true))
  await request(p,'approve',()=>button(p,'复核映射').click())
  await shot(p,'mappings')
  await select(p,'企业与渠道','Product')
  await tab(p,'质量与对账')
  await request(p,'review',async()=>{
    await button(p,'复核').click()
    await prompt(p,'CHECK-03')
  })
  await shot(p,'review')
  for(const [group,name] of [['企业与渠道','Distributer'],['生码与包装','CodeRelation'],['单据与库存','SheetDetail'],['单据与库存','Stock'],['活动与布奖','Sails'],['扫码中奖与支付','Winner'],['扫码中奖与支付','wx_mch_pay_log'],['兑换与核销','t_activity_order_item']]){
    await select(page,group,name)
    await shot(page,name)
    await button(page,'详情').click()
    await page.locator('.el-drawer:visible .el-descriptions').waitFor()
    if(name==='CodeRelation'){
      await request(page,'browse',()=>button(page,'下级包装 →').click())
      await page.locator('.fields').first().waitFor()
      await shot(page,'children')
    }else await page.keyboard.press('Escape')
    await page.locator('.el-drawer:visible').waitFor({state:'hidden'})
  }
  const reader=await signIn(browser,'reader')
  await menu(reader.page,'南大采集中心')
  await wait(reader.page)
  assert.equal(await button(reader.page,'立即采集').count(),0)
  denied(await reader.call('board',{source:'flow',page:1,size:20},true))
  denied(await reader.call('board',{source:'b_master',page:1,size:20},true))
  denied(await reader.call('dispatch',{source:'flow',action:'full'},true))
  denied(await reader.call('export',{source:'master',table:'Company',page:1,size:20},true))
  const foreign=await signIn(browser,'foreignorg')
  denied(await foreign.call('board',{source:'master',page:1,size:20},true))
  const historic=data(await operator.call('browse',{source:'flow',table:'SheetDetail',page:1,size:100},true))
  const exportPage={source:'flow',table:'SheetDetail',round:historic.round,page:1,size:100}
  assert.equal(data(await operator.call('export',exportPage,true)).items.length,100)
  await revoked(async()=>{
    for(const method of ['browse','export']){
      const deniedPage=await operator.call(method,{...exportPage,page:2},true)
      denied(deniedPage)
      assert.ok(deniedPage.trace)
      progress('Revoked '+method+' page 2 with trace PASS')
    }
    await button(page,'刷新').click()
    await page.locator('.g1-panel .el-alert--error').first().waitFor()
    assert.equal(await page.locator('.fields').count(),0)
    await shot(page,'revoked')
  })
  await button(page,'刷新').click()
  await wait(page)
  progress('PASS G103 browser')
}
