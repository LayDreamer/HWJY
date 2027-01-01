import test from 'node:test'
import assert from 'node:assert/strict'
import { existsSync, readFileSync } from 'node:fs'
import vm from 'node:vm'
import { parse } from '@vue/compiler-sfc'
import * as vue from 'vue'
import ts from 'typescript'

const tick = () => new Promise((resolve) => setImmediate(resolve))
const ok = (data) => ({ success: true, data })
const orgId = '9007199254740993'
const scope = {
  orgId,
  subjectId: '01',
  userId: '1',
  actions: ['page', 'create', 'board', 'import', 'Resolve'],
  permissions: ['list', 'edit', 'preview', 'inbox'],
}
const root = new URL('../src/', import.meta.url)

// Exercise each production setup, including its actual storage listener, watchers and request generation.
// Only UI prompts, timers, navigation and the server transport are simulated.
async function fixture(module) {
  let serial = 0
  const calls = []
  const handlers = {}
  const readers = {}
  const held = []
  const disposers = []
  const dom = {
    addEventListener: (key, fn) => (readers[key] ??= new Set()).add(fn),
    removeEventListener: (key, fn) => readers[key]?.delete(fn),
    setInterval: (fn) => held.push(fn),
    setTimeout() {},
    visibilityState: 'visible',
  }
  const key = 'app:admin-token-info'
  const token = (uid) => 'lab.' + Buffer.from('{"ti":"01","uid":' + uid + '}').toString('base64url') + '.' + ++serial
  const info = { loginBatch: 'first', accessToken: token(1) }
  const user = { userInfos: vue.reactive({ token: info.accessToken, authBtnList: ['read', 'write'] }), getTokenInfo: () => info }
  const charge = () => readers.storage?.forEach((f) => f({ key }))
  const renew = () => {
    info.accessToken = token(1)
    user.userInfos.token = info.accessToken
    charge()
  }
  const replace = (uid = 1) => {
    info.loginBatch = 'next'
    info.accessToken = token(uid)
  }
  const row = {
    id: '02',
    ownerId: '1',
    status: 'draft',
    kind: 'campaign',
    revision: 1,
    enabled: true,
    name: 'demo',
    config: { availableCents: 1499900 },
  }
  const call = async (op) => {
    calls.push(op)
    if (handlers[op]) return handlers[op]()
    return ok(
      op === 'scope' ? scope : op === 'inbox' ? [row] : op === 'preview' ? { ...row, until: null } : op === 'detail' ? row : { items: [], total: 0 }
    )
  }
  const api = new Proxy({}, { get: (_target, prop) => () => call(prop) })
  class Client {
    constructor() {
      return api
    }
  }
  const deps = {
    'vue-router': { useRoute: () => ({ path: '/marketing/stocktake' }) },
    vue: {
      ...vue,
      onMounted: (fn) => (readers.mount ??= new Set()).add(fn),
      onActivated() {},
      onDeactivated() {},
      onBeforeUnmount: (fn) => disposers.push(fn),
    },
    'element-plus': { ElMessage: { success() {} } },
    '/@/utils/storage': { Local: { get: () => info, getKey: () => key } },
    '/@/stores/userInfo': { useUserInfo: () => user, adminTokenInfoKey: 'admin-token-info' },
    '/@/api/stocktake/Stocktake': { StocktakeApi: Client },
    '/@/api/codeTrace/client': { traceApi: api },
    '/@/api/unit-review/UnitReview': { UnitReviewApi: Client },
    './CampaignDesign': { CampaignDesignApi: Client },
  }
  function load(path, names) {
    const src = readFileSync(new URL(path, root), 'utf8')
    const code = names ? parse(src).descriptor.scriptSetup.content + '\nexport { ' + names + ' }' : src
    const js = ts.transpileModule(code, { compilerOptions: { target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.CommonJS } }).outputText
    const exports = {}
    vm.runInNewContext(js, {
      exports,
      crypto,
      atob,
      require: (name) => deps[name],
      window: dom,
      document: dom,
      clearTimeout() {},
      clearInterval() {},
      defineProps: () => ({ permission: 'Resolve', scope }),
      defineEmits: () => () => {},
    })
    return exports
  }
  deps['/@/utils/loginScope'] = load('utils/loginScope.ts')
  if (existsSync(new URL('utils/pageLogin.ts', root))) deps['/@/utils/pageLogin'] = load('utils/pageLogin.ts')
  let ui, draft, action
  if (module === 'A03') {
    const path = 'views/marketing/codeTrace/shared/'
    deps['./requests'] = load(path + 'requests.ts')
    ui = load(path + 'Workspace.vue', 'scope, refresh, warning')
    deps['../shared/requests'] = deps['./requests']
    deps['../shared/display'] = load(path + 'display.ts')
    draft = load('views/marketing/codeTrace/trace/TraceReader.vue', 'raw').raw
    action = ui.refresh
  } else if (module === 'A04') {
    const path = 'views/g1/unit-review/'
    deps['./review'] = load(path + 'review.ts')
    deps['./session'] = load(path + 'session.ts')
    ui = load(path + 'index.vue', 'scope, batch, refresh, query')
    draft = ui.batch
    action = ui.refresh
  } else if (module === 'A05') {
    const path = 'views/marketing/stocktake/'
    deps['./model'] = load(path + 'model.ts')
    deps['./session'] = load(path + 'session.ts')
    ui = load(path + 'index.vue', 'scope, keyword, reload, retry, create, savePlan, drawer')
    draft = ui.keyword
    action = ui.reload
  } else {
    const path = 'views/marketing/campaign-design/'
    deps['./display'] = load(path + 'display.ts')
    deps['/@/api/marketing/workbench'] = load('api/marketing/workbench.ts')
    ui = load(path + 'workspace.ts').useWorkspace()
    draft = vue.toRef(ui, 'name')
    action = ui.reload
  }
  readers.mount.forEach((mount) => mount())
  await tick()
  const grant = () => vue.unref(ui.scope)
  assert.equal(grant()?.orgId, orgId)
  draft.value = 'local draft'
  return { ui, grant, draft, calls, handlers, replace, renew, action, charge, user, row, held, dispose: () => disposers.forEach((fn) => fn()) }
}

for (const module of ['A03', 'A04', 'A05', 'A06']) {
  test(module + ' retains a draft on normal same-login token renewal', async () => {
    const p = await fixture(module)
    p.renew()
    await tick()
    assert.equal(p.grant()?.orgId, orgId)
    assert.equal(p.draft.value, 'local draft')
    p.dispose()
  })
  test(module + ' rejects direct refresh on an old page before a storage event arrives, even on same-user login', async () => {
    const p = await fixture(module)
    const before = p.calls.length
    p.replace()
    await p.action()
    await tick()
    assert.equal(p.calls.length, before)
    assert.equal(p.grant(), undefined)
    p.dispose()
  })
  test(module + ' drops a delayed scope response after a different user logs in and before the storage event', async () => {
    const p = await fixture(module)
    let deliver
    p.handlers.scope = () => new Promise((resolve) => (deliver = resolve))
    const pending = p.action()
    await tick()
    const before = p.calls.length
    p.replace(2)
    deliver(ok(scope))
    await pending
    await tick()
    assert.equal(p.grant(), undefined)
    assert.equal(p.calls.length, before)
    p.dispose()
  })
  test(module + ' invalidates cached grants on permission loss and on cross-tab login changes', async () => {
    for (const trigger of ['permissions', 'storage']) {
      const p = await fixture(module)
      if (trigger === 'permissions') p.user.userInfos.authBtnList = []
      else {
        p.replace(2)
        p.charge()
      }
      await tick()
      assert.equal(p.grant(), undefined)
      p.dispose()
    }
  })
}

test('A05 a captured timeout retry cannot reuse another login on the same organization', async () => {
  const p = await fixture('A05')
  p.handlers.create = () => {
    throw Error('lost response')
  }
  p.ui.create()
  p.ui.savePlan({ productCode: '00017' })
  await tick()
  const retry = p.ui.retry.value
  assert.equal(typeof retry, 'function')
  p.replace(2)
  await retry()
  assert.equal(p.calls.filter((name) => name === 'create').length, 1)
  assert.equal(p.ui.drawer.value, false)
  assert.equal(p.ui.retry.value, undefined)
  p.dispose()
})
test('A06 a late trial response cannot reopen a closed preview and revoke must clear inbox', async () => {
  const p = await fixture('A06')
  p.ui.switchTab('inbox')
  await tick()
  assert.equal(p.ui.rows.length, 1)
  await p.ui.run(() => p.ui.present(p.row))
  assert.equal(p.ui.preview.id, p.row.id)
  let deliver
  p.handlers.preview = () => new Promise((resolve) => (deliver = resolve))
  const pending = p.ui.run(() => p.ui.present(p.row, 'mobile'))
  await tick()
  p.ui.dismissPreview()
  deliver(ok({ ...p.row, until: null }))
  await pending
  assert.equal(p.ui.preview, undefined)
  p.handlers.preview = () => ({ success: false, code: 'M02.Expired' })
  await p.ui.run(() => p.ui.present(p.row))
  assert.equal(p.ui.rows.length, 0)
  assert.equal(p.ui.total, 0)
  p.dispose()
})

test('A06 an expired grant invalidates its stale inbox even if no preview was open', async () => {
  const p = await fixture('A06')
  p.ui.switchTab('inbox')
  await tick()
  assert.equal(p.ui.rows.length, 1)
  p.handlers.preview = () => ({ success: false, code: 'M02.Expired' })
  await p.ui.run(() => p.ui.present(p.row))
  assert.equal(p.ui.rows.length, 0)
  assert.equal(p.ui.total, 0)
  p.dispose()
})
test('A06 coverage presents pool capacity separately from unknown item count and zero guarantees', () => {
  const source = parse(readFileSync(new URL('views/marketing/campaign-design/TrialPanel.vue', root), 'utf8')).descriptor
  const code = source.scriptSetup.content + '\nexport { counts }'
  const js = ts.transpileModule(code, { compilerOptions: { target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.CommonJS } }).outputText
  const exports = {}
  const budget = { poolSlots: 36, prizeSlots: 24, distinctItems: null, guaranteedCount: 0 }
  vm.runInNewContext(js, { exports, require: () => vue, defineProps: () => ({ trial: { budget } }), defineEmits() {} })
  const values = Object.fromEntries(exports.counts.value)
  assert.equal(values['奖池名额'], 36)
  assert.equal(values['中奖名额'], 24)
  assert.equal(values['去重实物数量'], null)
  assert.equal(values['可保障数量'], 0)
  assert.match(source.template.content, /value == null \? '待核'/)
})
test('A06 an open idle inbox rechecks effective invitations before another preview', async () => {
  const p = await fixture('A06')
  p.ui.switchTab('inbox')
  await tick()
  assert.equal(p.ui.rows.length, 1)
  p.handlers.inbox = () => ok([])
  p.held.forEach((handler) => handler())
  await tick()
  assert.equal(p.ui.rows.length, 0)
  assert.equal(p.ui.total, 0)
  p.dispose()
})

for (const phase of ['profile', 'menus', 'late denial']) {
  test('Vue3: changed login cancels menu initialization without clearing the new login at ' + phase, async () => {
    const code = readFileSync(new URL('router/backEnd.ts', root), 'utf8').replaceAll(/import\.meta\.glob\([^\n]+\)/g, '{}')
    const js = ts.transpileModule(code, { compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 } }).outputText
    const exports = {}
    let owner = 'A',
      reads = 0,
      added = 0
    const modules = {
      '/@/utils/loginScope': { loginScope: () => owner },
      '/@/stores/userInfo': {
        useUserInfo: () => ({
          getToken: () => 'fixture',
          setUserInfos: async () => {
            if (phase === 'profile') owner = 'B'
          },
        }),
      },
      '/@/router/route': { dynamicRoutes: [{}], notFoundAndNoPower: [], commonRoutes: [{ path: '/' }] },
      '/@/router/index': {
        formatFlatteningRoutes: (items) => items,
        formatTwoStageRoutes: () => [{ children: [] }],
        router: { addRoute: () => ++added },
      },
      '/@/stores/requestOldRoutes': { useRequestOldRoutes: () => ({ setRequestOldRoutes() {} }) },
      '/@/stores/routesList': { useRoutesList: () => ({ setRoutesList() {} }) },
      '/@/stores/tagsViewRoutes': { useTagsViewRoutes: () => ({ setTagsViewRoutes() {} }) },
      '/@/utils/tree': { listToTree: (items) => items },
      '/@/api/admin/Auth': {
        AuthApi: class {
          async getUserMenus() {
            ++reads
            owner = 'B'
            if (phase === 'late denial') throw Error('access denied')
            return ok([{ id: '01', name: 'marketing/stocktake', viewPath: 'marketing/stocktake/index' }])
          }
        },
      },
    }
    vm.runInNewContext(js, { window: { nextLoading: true }, exports, require: (name) => modules[name] })
    const outcome = await exports.initBackEndControlRoutes()
    assert.equal(reads, phase === 'profile' ? 0 : 1)
    assert.equal(added, 0)
    assert.equal(outcome, null)
  })
}
