import { strict as assert } from 'node:assert'
import { randomUUID } from 'node:crypto'
import { readFileSync } from 'node:fs'
import { test } from 'node:test'
import vm from 'node:vm'
import ts from 'typescript'
import * as vue from 'vue'

function load(path, modules = {}, env = {}) {
  const source = readFileSync(new URL('../src/' + path + '.ts', import.meta.url), 'utf8')
  const { outputText } = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 } })
  const exports = {}
  vm.runInNewContext(outputText, { exports, require: (name) => modules[name], crypto: { randomUUID }, ...env })
  return exports
}
const directory = 'views/marketing/campaign-design/'
const display = load(directory + 'display')
const mockApi = (request) =>
  load('api/marketing/workbench', {
    './CampaignDesign': load('api/marketing/CampaignDesign', {
      '../admin/http-client': {
        ContentType: { Json: 'application/json' },
        HttpClient: class {
          request = request
        },
      },
    }),
  })
const ok = (data) => ({ success: true, data })
const wait = () => new Promise((resolve) => setImmediate(resolve))

function studio(request) {
  const callbacks = {}
  const life = {
    ...vue,
    onMounted: (f) => (callbacks.mount = f),
    onBeforeUnmount: (f) => (callbacks.unmount = f),
    onActivated() {},
    onDeactivated() {},
  }
  const dom = { addEventListener: (name, f) => (callbacks[name] = f), removeEventListener() {}, setInterval() {}, setTimeout() {} }
  const api = mockApi(request)
  const modules = { vue: life, 'element-plus': { ElMessage: { success() {} } }, './display': display, '/@/api/marketing/workbench': api }
  let login = 'first'
  modules['/@/utils/pageLogin'] = load('utils/pageLogin', {
    vue: life,
    '/@/stores/userInfo': { useUserInfo: () => ({ userInfos: {} }) },
    '/@/utils/loginScope': {
      loginScope: () => login,
      onLoginChange: (check) => {
        callbacks.storage = () => { login = 'next'; check() }
        return () => {}
      },
    },
  })
  const w = load(directory + 'workspace', modules, { window: dom, document: dom, clearInterval() {}, clearTimeout() {} }).useWorkspace()
  callbacks.mount()
  return { w, callbacks }
}

test('M02 displays cents, field locations and nested version differences without dropping zero', () => {
  assert.match(display.yuan(1499900), /14,999\.00/)
  assert.match(display.yuan(100), /1\.00/)
  assert.equal(display.stepFor('groups[1].roster'), 2)
  assert.equal(display.stepFor('materialUntil'), 6)
  assert.equal(display.stepFor('pools[1].prizes[2].value'), 4)
  assert.equal(display.fieldName('pools[0].prizes[1].priceCents'), '奖池 #1 / 奖项 #2 / 单价')
  const d = display.diff({ groups: [{ priority: 0 }] }, { groups: [{ priority: 1 }] }, { groups: [{ priority: 2 }] })
  assert.equal(d.length, 1)
  assert.equal(d[0].original, '0')
  assert.equal(d[0].latest, '1')
  assert.equal(d[0].mine, '2')
})

test('M02 only explicit sample application replaces target context and keeps campaign rewards', () => {
  const source = {
    groups: [{ region: 'B', roster: 'B-v1', priority: 2, stack: true, stackApproval: 'STACK-01' }],
    requestedCents: 1600000,
    pools: [{ key: 'main' }],
  }
  const c = { groups: [{ region: '', roster: '', priority: 8 }], pools: [{ key: 'extra' }], requestedCents: 0 }
  display.applyExample(c, source)
  assert.equal(c.groups[0].roster, 'B-v1')
  assert.equal(c.groups[0].priority, 8)
  assert.equal(c.requestedCents, 1600000)
  assert.equal(c.pools[0].key, 'extra')
  assert.equal(source.groups[0].priority, 2)
})

test('M02 preview deadlines reject missing timezone parse and include the exact deadline in expiry', () => {
  const until = '2029-02-01T00:00:00+08:00'
  assert.equal(display.expired(until, Date.parse(until) - 1), false)
  assert.equal(display.expired(until, Date.parse(until)), true)
  assert.equal(display.expired('invalid'), true)
  assert.equal(display.expired(null), false)
})

test('M02 writes reuse a key only for uncertain identical retries and pin the original scope', async () => {
  const calls = []
  const call = mockApi(async (r) => {
    calls.push(r)
    return calls.length < 3 ? { success: false } : ok({ revision: 2 })
  }).createApi()
  const input = { id: '9007199254740993', revision: 1, action: 'save', config: { requestedCents: 1500000 } }
  await assert.rejects(call('edit', input))
  assert.equal(calls.length, 0)
  await assert.rejects(call('edit', input, 'A'))
  await assert.rejects(call('edit', input, 'A'))
  const third = call('edit', input, 'B')
  input.config.requestedCents = 1600000
  await third
  await call('edit', input, 'B')
  await call('edit', input, 'B')
  const keys = calls.map((r) => r.headers['Idempotency-Key'])
  assert.equal(keys[0], keys[1])
  assert.notEqual(keys[1], keys[2])
  assert.notEqual(keys[2], keys[3])
  assert.notEqual(keys[3], keys[4])
  assert.equal(calls[2].body.config.requestedCents, 1500000)
  assert.equal(calls[2].body.id, input.id)
  assert.equal(calls[2].body.expectedOrgId, 'B')
  assert.ok(calls.every((r) => r.secure && r.method === 'POST' && !r.query && !r.path.includes('?')))
})

test('M02 service errors do not echo request bodies or transport details', async () => {
  const request = mockApi(async () => {
    throw { response: { status: 403, data: { msg: 'test/sensitive-body' } } }
  }).createApi()
  await assert.rejects(request('scope'), (e) => e.code === 'M02.Scope' && !e.message.includes('sensitive-body'))
})

const scope = { orgId: 'A', userId: 'u', permissions: ['list', 'detail', 'edit', 'trial', 'preview'] }
const row = {
  id: '12',
  ownerId: 'u',
  status: 'draft',
  kind: 'campaign',
  revision: 7,
  enabled: true,
  name: '演示',
  config: { availableCents: 1499900 },
}
const reply = (req) => (req.path.endsWith('/scope') ? ok(scope) : req.path.endsWith('/list') ? ok({ items: [row], total: 1 }) : ok(row))

test('M02 a late detail response cannot refill a stale workspace after another session appears', async () => {
  let deliver
  const { w, callbacks } = studio(async (req) => (req.path.endsWith('/detail') ? new Promise((resolve) => (deliver = resolve)) : reply(req)))
  await wait()
  assert.equal(w.rows.length, 1)
  const pending = w.run(() => w.load(row.id))
  callbacks.storage({ key: 'app:admin-token-info' })
  deliver(ok(row))
  await pending
  assert.equal(w.rows.length, 0)
  assert.equal(w.current, undefined)
  assert.equal(w.scope, undefined)
  assert.equal(w.busy, false)
  callbacks.unmount()
})

test('M02 stale save shows original, current and local values without silently replaying changes', async () => {
  let changed = false
  const { w, callbacks } = studio(async (req) => {
    if (req.path.endsWith('/edit')) {
      changed = true
      return { success: false, code: 'M02.Stale' }
    }
    if (changed && req.path.endsWith('/detail')) return ok({ ...row, revision: 8, config: { availableCents: 1500000 } })
    return reply(req)
  })
  await wait()
  await w.run(() => w.load(row.id))
  assert.ok(w.editable)
  w.c.availableCents = 1600000
  assert.equal(w.trial, undefined)
  await w.run(w.save)
  assert.equal(w.editable, false)
  assert.equal(w.conflict[0].original, display.yuan(1499900))
  assert.equal(w.conflict[0].latest, display.yuan(1500000))
  assert.equal(w.conflict[0].mine, display.yuan(1600000))
  callbacks.unmount()
})

test('M02 each preview, size switch and repeated scan revalidates the same saved version and clears on withdrawal', async () => {
  const previews = []
  const { w, callbacks } = studio(async (req) => {
    if (req.path.endsWith('/preview')) {
      previews.push(req.body)
      return previews.length === 4 ? { success: false, code: 'M02.Expired' } : ok({ ...row, until: null })
    }
    return reply(req)
  })
  await wait()
  await w.run(() => w.present(row))
  await w.run(() => w.present(row, 'mobile'))
  await w.run(() => w.present(row, 'mobile', 'old'))
  assert.equal(w.preview.id, row.id)
  await w.run(() => w.present(row, 'mobile', 'old'))
  assert.equal(w.preview, undefined)
  assert.equal(previews.length, 4)
  assert.ok(previews.every((r) => r.revision === 7 && r.expectedOrgId === 'A' && r.id === row.id))
  assert.match(w.error, /撤销/)
  callbacks.unmount()
})
