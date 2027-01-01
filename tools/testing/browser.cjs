// Offline smoke test of a fresh frontend build. Never contact configured APIs.
const { chromium } = require('playwright-core')
const { createServer } = require('node:http')
const fs = require('node:fs')
const path = require('node:path')
const assert = require('node:assert/strict')
const dist = path.resolve(__dirname, '../../ui/zhontai.ui.admin.vue3/dist')
const server = createServer((req, res) => {
  const pathname = new URL(req.url, 'http://localhost').pathname
  const file = path.resolve(dist, '.' + (pathname === '/' ? '/index.html' : pathname))
  if (!file.startsWith(dist + path.sep) || !fs.existsSync(file) || !fs.statSync(file).isFile()) {
    res.writeHead(404).end()
    return
  }
  const types = { '.html': 'text/html', '.css': 'text/css', '.js': 'text/javascript', '.svg': 'image/svg+xml' }
  res.setHeader('Content-Type', types[path.extname(file)] || 'application/octet-stream')
  fs.createReadStream(file).pipe(res)
})
async function run() {
  assert(fs.existsSync(path.join(dist, 'index.html')), '先构建前端')
  const browser = await chromium.launch({ channel: 'msedge', headless: true })
  try {
    await new Promise(resolve => server.listen(0, '127.0.0.1', resolve))
    const origin = 'http://127.0.0.1:' + server.address().port
    const page = await browser.newPage({ serviceWorkers: 'block' })
    await page.route('**/*', route => new URL(route.request().url()).origin === origin ? route.continue() : route.abort())
    await page.goto(origin)
    await page.locator('input[type=password]').first().waitFor({ timeout: 15000 })
    assert(await page.locator('input').count() >= 2)
    console.log('PASS offline login form')
  } finally {
    server.close()
    await browser.close()
  }
}
run().catch(e => { console.error(e.message); process.exitCode = 1 })
