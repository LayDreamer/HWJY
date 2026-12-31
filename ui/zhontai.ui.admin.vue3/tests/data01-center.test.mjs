import assert from 'node:assert/strict'
import { randomUUID } from 'node:crypto'
import { readFileSync } from 'node:fs'
import test from 'node:test'
import vm from 'node:vm'
import ts from 'typescript'
import * as vue from 'vue'

const script = readFileSync(new URL('../src/views/data01/Center.vue', import.meta.url), 'utf8')
  .split('<script setup lang="ts">')[1].split('</script>')[0]

function center(demo, pathname, fetch) {
  const source = script.replaceAll('import.meta.env.VITE_HWJY_DEMO', JSON.stringify(demo)) +
    '\nexport { token, request, load, totals, logout, error, busy }'
  const { outputText } = ts.transpileModule(source, {
    compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
  })
  const exports = {}
  let mount
  const modules = {
    vue: { ...vue, onMounted: fn => { mount = fn } },
    './menu': { menu: ['objects', 'issues', 'jobs'].map(key => [key, key]) },
    'element-plus': { ElMessage: { error: assert.fail } },
    '/@/stores/userInfo': { useUserInfo: () => ({ getTokenInfo: () => ({ accessToken: 'session-fixture' }) }) },
  }
  vm.runInNewContext(outputText, {
    window: { location: { pathname } }, exports, crypto: { randomUUID }, fetch, require: name => modules[name],
  })
  return { ...exports, mount }
}

const response = data => ({ ok: true, json: async () => ({ data }) })

test('Data center uses the existing session only on the explicit synthetic route', async () => {
  for (const [mode, path] of [['', '/data01/center'], ['synthetic-v1', '/standalone']]) {
    const calls = []
    const page = center(mode, path, async (_, options) => { calls.push(options.headers.Authorization); return response({}) })
    page.mount()
    await assert.rejects(page.request('me'), /请先登录/)
    assert.deepEqual(calls, [])
    page.token.value = 'standalone-fixture'
    await page.request('me')
    assert.deepEqual(calls, ['Bearer standalone-fixture'])
  }
  const calls = []
  const page = center('synthetic-v1', '/data01/center', async (url, options) => {
    calls.push([url, options.headers.Authorization])
    return response({ items: [], total: 1 })
  })
  page.mount()
  await new Promise(resolve => setImmediate(resolve))
  assert.deepEqual(calls[0], ['/api/data01/v1/me', 'Bearer session-fixture'])
  assert.equal(page.totals.value.length, 4)
  assert.ok(calls.every(([, auth]) => auth === 'Bearer session-fixture'))
})

test('Data center drops late dashboard totals and errors after logout', async () => {
  for (const fail of [false, true]) {
    const pending = []
    const page = center('', '/', async (_, options) => {
      if (JSON.parse(options.body).size === 10) return response({ items: [], total: 0 })
      return new Promise((resolve, reject) => pending.push(() => fail ? reject(Error('stale')) : resolve(response({ total: 1 }))))
    })
    page.token.value = 'standalone-fixture'
    const load = page.load()
    await new Promise(resolve => setImmediate(resolve))
    assert.equal(pending.length, 4)
    page.logout()
    pending.forEach(finish => finish())
    await load
    assert.equal(page.totals.value.length, 0)
    assert.equal(page.error.value, '')
    assert.equal(page.busy.value, false)
  }
})
