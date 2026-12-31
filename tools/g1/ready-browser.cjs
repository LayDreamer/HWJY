// Same synthetic identities and local UI flow as the original center suite.
const { chromium } = require('playwright-core')
const assert = require('node:assert/strict')
const web = 'http://127.0.0.1:18601', api = 'http://127.0.0.1:18602'
let step = 'login'
async function run() {
  const browser = await chromium.launch({ channel: 'chrome', headless: true, args: ['--disable-background-networking','--disable-component-update'] })
  try {
    const page = await browser.newPage({ viewport: { width: 1600, height: 1000 }, serviceWorkers:'block' })
    page.setDefaultTimeout(25000)
    await page.route('**/*', route => [web,api].includes(new URL(route.request().url()).origin) ? route.continue() : route.abort())
    await page.goto(web)
    await page.getByPlaceholder('请输入账号').first().fill('operator')
    await page.getByPlaceholder('请输入密码').first().fill(require('fs').readFileSync(0,'utf8').trim())
    await page.locator('.login-content-submit:visible').first().click()
    await page.locator('.login-content-submit:visible').waitFor({state:'hidden'})
    await page.locator('.layout-container, .layout-navbars, .layout-main, .el-aside').first().waitFor({state:'attached'})
    step='board'
    await page.goto(web+'/platform/system/g1-center')
    await page.locator('.nd-activity').filter({hasText:'最近任务活动'}).waitFor()
    assert.equal(await page.locator('.g1-filters .el-radio-button').count(),6)
    await page.locator('.nd-check').filter({hasText:/独立进程 在线.*最近心跳 20.*源端预检/}).waitFor()
    assert.doesNotMatch(await page.locator('.nd').innerText(),/password=|server=|HWJY_SECRET_/i)
    step='audit'
    await page.locator('.nd').getByText(/接入检查与企业授权/).first().click()
    await page.locator('.nd .contract').filter({hasText:'Company V'}).first().waitFor()
    await page.locator('.nd').getByText(/最近操作/).first().waitFor()
    for (const [label,expected] of [['任务管理','最近关联轮次'],['运行监控','最近十批']]) {
      step=label
      await page.getByRole('tab',{name:label,exact:true}).click()
      await page.locator('.nd .el-loading-mask').first().waitFor({state:'hidden'})
      await page.locator('.nd .el-table__expand-icon').first().click()
      await page.locator('.nd .el-table__expanded-cell').getByText(new RegExp(expected)).first().waitFor()
    }
    console.log('Chrome login, 6 groups, activity, preflight, audit, task and batch details PASS')
  } finally { await browser.close() }
}
run().catch(e=>{console.error('Browser',step,e.name); process.exitCode=1})
