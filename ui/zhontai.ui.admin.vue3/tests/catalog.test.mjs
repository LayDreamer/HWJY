import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import test from 'node:test'
import { fileURLToPath } from 'node:url'
import vm from 'node:vm'
import { parse } from '@vue/compiler-sfc'
import * as vue from 'vue'
import ts from 'typescript'

const read = (path) => readFileSync(new URL(path, import.meta.url), 'utf8')
const source = parse(read('../src/views/public/catalog/index.vue')).descriptor.scriptSetup.content
const apiSource = read('../src/api/admin/Catalog.ts')
function execute(code, imports) {
  const js = ts.transpileModule(code, { compilerOptions: { target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.CommonJS } }).outputText
  const exports = {}
  vm.runInNewContext(js, { exports, crypto, require: (name) => imports[name] })
  return exports
}
const success = (data) => ({ success: true, data })
const orgA = { orgName: '合成组织', orgId: '9007199254741001' }
const orgB = { orgName: '合成乙厂', orgId: '9007199254741003' }
const denied = () => {
  throw Object.assign(new Error('scope denied'), { response: { status: 403, data: { code: 'Pub.Scope' } } })
}
function deferred() {
  let resolve
  const promise = new Promise((finish) => {
    resolve = finish
  })
  return { resolve, promise }
}
const unit = { id: '9007199254740993', name: '件', code: '0001', spec: '', unitId: null, unitName: null, enabled: true, revision: 7 }
const product = { ...unit, id: '9007199254740995', unitId: unit.id, unitName: unit.name, name: '样品', spec: '大号' }

// 运行实际 SFC 的 setup 与 CatalogApi，仅替换 HTTP 发送、权限来源和提示框。
function fixture() {
  const calls = []
  const hooks = {}
  const messages = []
  const session = { userInfos: vue.reactive({ token: 'synthetic-session' }) }
  const handlers = {
    scope: () => success(orgA),
    page: (query) => success({ total: '1', items: [query.kind === 'unit' ? unit : product] }),
    options: () => success({ total: 21, items: [unit] }),
    detail: (query) => success(query.kind === 'unit' ? unit : product),
  }
  class HttpClient {
    async request(request) {
      assert.equal(request.secure, true)
      assert.match(request.path, /^\/api\/admin\/catalog\//)
      assert.equal('orgId' in (request.query ?? {}), false)
      calls.push(request)
      const action = request.path.split('/').at(-1)
      return handlers[action] ? handlers[action](request.query, request) : success(unit.id)
    }
  }
  const api = execute(apiSource, { './http-client': { HttpClient, ContentType: { Json: 'application/json' } } })
  const grants = new Set()
  const ui = execute(
    source +
      '\nexport { search, reset, keyword, page, rows, goTo, orgId, orgName, failed, kind, canChoose, hasActions, open, close, visible, draft, record, findUnits, remoteUnits, loadUnits, units, unitTotal, save, toggle, retryToggle, pending, total, ready, loading, saving }',
    {
      '/@/utils/loginScope': { loginScope: () => session.batch || 'A', onLoginChange: (fn) => { hooks.storage = fn; return () => {} } },
      '/@/api/admin/Catalog': api,
      '/@/stores/userInfo': { useUserInfo: () => session },
      '/@/utils/authFunction': { auth: (code) => grants.has(code) },
      vue: {
        ...vue,
        onMounted: (fn) => (hooks.mount = fn),
        onActivated: (fn) => (hooks.activate = fn),
        onDeactivated: (fn) => (hooks.deactivate = fn),
        onBeforeUnmount: (fn) => (hooks.unmount = fn),
      },
      'element-plus': {
        ElMessage: { success: (value) => messages.push(value), warning() {} },
        ElMessageBox: { confirm: async (...args) => (handlers.confirm ? handlers.confirm(...args) : true) },
      },
      '@element-plus/icons-vue': {},
    }
  )
  return { ui, calls, handlers, grants, hooks, messages, session }
}

test('PUB-01 page keeps long IDs and leading zeros, then clears the list on revoked scope', async () => {
  const { ui, calls, handlers } = fixture()
  ui.keyword.value = ' 0001 '
  await ui.goTo(2)
  assert.equal(calls[0].path, '/api/admin/catalog/scope')
  assert.equal(calls[1].path, '/api/admin/catalog/page')
  assert.equal(calls[1].query.page, 2)
  assert.equal(calls[1].query.keyword, '0001')
  assert.equal(calls[1].query.expectedOrgId, orgA.orgId)
  assert.equal(ui.rows.value[0].id, product.id)
  handlers.scope = () => ({ success: false, code: 'Pub.Scope' })
  await ui.search()
  assert.equal(calls.length, 3)
  assert.equal(ui.rows.value.length, 0)
  assert.equal(ui.orgName.value, '')
  assert.equal(ui.failed.value, true)
})

test('PUB-01 delayed product results cannot overwrite the unit tab', async () => {
  const { ui, handlers } = fixture()
  let finish, start
  const old = new Promise((resolve) => {
    finish = resolve
  })
  const started = new Promise((resolve) => {
    start = resolve
  })
  const page = handlers.page
  handlers.page = () => {
    start()
    return old
  }
  const pending = ui.search()
  await started
  handlers.page = page
  ui.kind.value = 'unit'
  await ui.reset()
  finish(success({ total: 1, items: [product] }))
  await pending
  assert.equal(ui.rows.value[0].id, unit.id)
})

test('PUB-01 permission-dependent controls and enabled-only remote unit lookup', async () => {
  const { ui, calls } = fixture()
  assert.equal(ui.hasActions.value, false)
  assert.equal(ui.canChoose.value, false)
  ui.kind.value = 'unit'
  assert.equal(ui.canChoose.value, true)
  const editor = fixture()
  editor.grants.add('api:admin:catalog:options')
  editor.grants.add('api:admin:catalog:detail')
  assert.equal(editor.ui.canChoose.value, true)
  assert.equal(editor.ui.hasActions.value, true)
  await editor.ui.search()
  await editor.ui.open()
  await editor.ui.findUnits(' 0001 ')
  await editor.ui.loadUnits(2)
  assert.equal(calls.length, 0)
  assert.equal(editor.calls.at(-1).path, '/api/admin/catalog/options')
  assert.equal(editor.calls.at(-1).query.keyword, '0001')
  assert.equal(editor.calls.at(-1).query.kind, 'unit')
  assert.equal(editor.calls.at(-1).query.expectedOrgId, orgA.orgId)
  assert.equal(editor.calls.at(-1).query.page, 2)
  assert.equal(editor.ui.units.value[0].id, unit.id)
})

test('PUB-01 save requires spec and unit, suppresses double click and reuses only the unchanged command key', async () => {
  const { ui, calls, handlers } = fixture()
  await ui.search()
  await ui.open()
  Object.assign(ui.draft.value, { code: product.code, name: product.name })
  await ui.save()
  ui.draft.value.spec = product.spec
  await ui.save()
  assert.equal(calls.length, 2)
  ui.draft.value.unitId = unit.id
  handlers.create = () => {
    throw new Error('network timeout')
  }
  await Promise.all([ui.save(), ui.save()])
  await ui.save()
  ui.draft.value.spec = '小号'
  delete handlers.create
  await ui.save()
  const writes = calls.filter((c) => c.method === 'POST')
  assert.equal(writes.length, 3)
  assert.equal(writes[0].path, '/api/admin/catalog/create')
  assert.equal(writes[0].query.kind, 'product')
  assert.equal(writes[0].body.code, product.code)
  assert.equal(writes[0].body.unitId, unit.id)
  assert.deepEqual(writes[0], writes[1])
  assert.ok(writes.every((write) => write.query.expectedOrgId === orgA.orgId))
  const keys = writes.map((c) => c.headers['Idempotency-Key'])
  assert.match(keys[0], /^[\da-f-]{36}$/)
  assert.equal(keys[0], keys[1])
  assert.notEqual(keys[1], keys[2])
  assert.equal(ui.visible.value, false)
})

test('PUB-01 read-only detail cannot write; edit and status commands send the original revision', async () => {
  const { ui, calls } = fixture()
  ui.kind.value = 'unit'
  await ui.search()
  await ui.open(unit, true)
  assert.equal(calls.at(-1).path, '/api/admin/catalog/detail')
  assert.equal(calls.at(-1).query.expectedOrgId, orgA.orgId)
  await ui.save()
  assert.equal(calls.length, 3)
  await ui.open(unit)
  ui.draft.value.name = '箱'
  await ui.save()
  await ui.toggle(unit)
  await ui.toggle({ ...unit, enabled: false, revision: 8 })
  const writes = calls.filter((c) => c.method === 'POST')
  assert.deepEqual(
    writes.map((c) => c.path.split('/').at(-1)),
    ['edit', 'disable', 'enable']
  )
  assert.deepEqual(
    writes.map((c) => c.query.revision),
    [7, 7, 8]
  )
  assert.ok(writes.every((c) => c.query.id === unit.id && c.query.kind === 'unit'))
  assert.ok(writes.every((c) => c.query.expectedOrgId === orgA.orgId))
  assert.equal(writes[0].body.name, '箱')
  assert.equal(writes[0].body.spec, '')
  assert.equal(writes[0].body.unitId, null)
  assert.equal(new Set(writes.map((c) => c.headers['Idempotency-Key'])).size, 3)
})

test('PUB-01 write rejection after revocation closes the editor and rechecks scope', async () => {
  const { ui, handlers, calls } = fixture()
  await ui.search()
  await ui.open(product)
  handlers.edit = handlers.scope = () => ({ success: false, code: 'Pub.Scope' })
  await ui.save()
  assert.equal(ui.visible.value, false)
  assert.equal(ui.rows.value.length, 0)
  assert.equal(calls.at(-1).path, '/api/admin/catalog/scope')
})

function assertCleared(ui) {
  assert.equal(ui.orgId.value, '')
  assert.equal(ui.orgName.value, '')
  assert.equal(ui.rows.value.length, 0)
  assert.equal(ui.total.value, 0)
  assert.equal(ui.visible.value, false)
  assert.equal(ui.record.value, undefined)
  assert.equal(ui.units.value.length, 0)
  assert.equal(ui.unitTotal.value, 0)
  assert.equal(ui.pending.value, undefined)
  assert.equal(ui.keyword.value, '')
  assert.equal(ui.page.value, 1)
  assert.equal(ui.ready.value, false)
  assert.equal(ui.saving.value, false)
  assert.equal(ui.loading.value, false)
  assert.deepEqual({ ...ui.draft.value }, { code: '', name: '', spec: '', unitId: null })
}

test('PUB-01 a newly authorized org cannot inherit the previous page, filter, candidates, draft or request key', async () => {
  const { ui, calls, handlers } = fixture()
  ui.keyword.value = '0001'
  await ui.goTo(2)
  await ui.open(product)
  await ui.findUnits('0001')
  handlers.edit = () => {
    throw new Error('timeout')
  }
  await ui.save()
  assert.ok(ui.pending.value)
  assert.equal(ui.units.value.length, 1)
  const prior = calls.length
  handlers.scope = () => success(orgB)
  await ui.goTo(3)
  await ui.save()
  await ui.findUnits('late')
  assertCleared(ui)
  assert.equal(ui.failed.value, true)
  assert.equal(calls.length, prior + 1)
  assert.equal(calls.at(-1).path, '/api/admin/catalog/scope')
  handlers.page = () => success({ total: 0, items: [] })
  await ui.search()
  assert.equal(ui.orgName.value, orgB.orgName)
  assert.equal(calls.at(-1).query.expectedOrgId, orgB.orgId)
  assert.equal(calls.at(-1).query.keyword, '')
  assert.equal(calls.at(-1).query.page, 1)
})

for (const action of ['page', 'detail', 'options', 'create', 'edit', 'enable', 'disable']) {
  test(`PUB-01 ${action} rejected on org change clears the editor and never resends under the new org`, async () => {
    const { ui, calls, handlers, messages } = fixture()
    await ui.search()
    if (action === 'create') {
      ui.kind.value = 'unit'
      await ui.reset()
      await ui.open()
      Object.assign(ui.draft.value, { code: unit.code, name: unit.name })
    }
    if (action === 'options' || action === 'edit') {
      await ui.open(product)
      await ui.findUnits('0001')
    }
    const before = calls.length
    // 伪造授权变化发生在服务端收到业务请求时，覆盖 scope 与 page 之间的间隙。
    handlers[action] = () => {
      handlers.scope = () => success(orgB)
      return denied()
    }
    if (action === 'page') await ui.goTo(2)
    if (action === 'detail') await ui.open(product, true)
    if (action === 'options') await ui.loadUnits(2)
    if (action === 'create' || action === 'edit') await ui.save()
    if (action === 'enable' || action === 'disable') await ui.toggle({ ...product, enabled: action === 'disable' })
    await ui.retryToggle()
    await ui.save()
    assertCleared(ui)
    assert.equal(ui.failed.value, true)
    assert.equal(messages.length, 0)
    const sent = calls.slice(before).filter((c) => !c.path.endsWith('/scope'))
    assert.equal(sent.length, 1)
    assert.equal(sent[0].path, '/api/admin/catalog/' + action)
    assert.equal(sent[0].query.expectedOrgId, orgA.orgId)
  })
}

for (const action of ['create', 'edit', 'enable', 'disable']) {
  test(`PUB-01 ${action} timeout after commit retries only the original org, action, revision, body and GUID`, async () => {
    const { ui, handlers, calls, messages } = fixture()
    ui.kind.value = 'unit'
    await ui.search()
    const receipts = new Set()
    let attempts = 0
    handlers[action] = (query, request) => {
      receipts.add([query.expectedOrgId, request.path, request.headers['Idempotency-Key']].join('/'))
      if (++attempts === 1) throw Object.assign(new Error('gateway timeout'), { response: { status: 504 } })
      return success(unit.id)
    }
    const toggling = action === 'enable' || action === 'disable'
    if (toggling) await ui.toggle({ ...unit, enabled: action === 'disable' })
    else {
      await ui.open(action === 'edit' ? unit : undefined)
      Object.assign(ui.draft.value, { code: unit.code, name: '样例盒' })
      await ui.save()
    }
    assert.equal(attempts, 1)
    assert.ok(ui.pending.value)
    assert.equal(messages.length, 0)
    const retry = toggling ? ui.retryToggle : ui.save
    await Promise.all([retry(), retry()])
    await retry()
    const writes = calls.filter((c) => c.method === 'POST')
    assert.equal(writes.length, 2)
    assert.equal(writes[0].query.expectedOrgId, orgA.orgId)
    assert.equal(writes[0].path, '/api/admin/catalog/' + action)
    assert.match(writes[0].headers['Idempotency-Key'], /^[\da-f]{8}-[\da-f]{4}-4[\da-f]{3}-[89ab][\da-f]{3}-[\da-f]{12}$/)
    assert.deepEqual(writes[0], writes[1])
    assert.equal(receipts.size, 1)
    assert.equal(ui.pending.value, undefined)
    assert.equal(messages.length, 1)
  })
}

test('PUB-01 timeout then authorized org change replays only against the old org and purges its key on rejection', async () => {
  const { ui, handlers, calls } = fixture()
  ui.kind.value = 'unit'
  await ui.search()
  await ui.open()
  Object.assign(ui.draft.value, { code: unit.code, name: unit.name })
  handlers.create = () => {
    throw new Error('timeout')
  }
  await ui.save()
  handlers.scope = () => success(orgB)
  handlers.create = denied
  await ui.save()
  await ui.save()
  assertCleared(ui)
  const writes = calls.filter((c) => c.method === 'POST')
  assert.equal(writes.length, 2)
  assert.equal(writes[0].query.expectedOrgId, orgA.orgId)
  assert.deepEqual(writes[0], writes[1])
  delete handlers.create
  await ui.search()
  await ui.open()
  Object.assign(ui.draft.value, { code: unit.code, name: unit.name })
  await ui.save()
  const fresh = calls.filter((c) => c.method === 'POST').at(-1)
  assert.equal(fresh.query.expectedOrgId, orgB.orgId)
  assert.notEqual(fresh.headers['Idempotency-Key'], writes[0].headers['Idempotency-Key'])
})

test('PUB-01 a late successful write and lookup cannot restore data or announce success after a scope rejection', async () => {
  const { ui, handlers, calls, messages } = fixture()
  await ui.search()
  await ui.open(product)
  const first = deferred()
  const rejection = deferred()
  const write = deferred()
  handlers.options = (query) => (query.keyword === 'first' ? first.promise : rejection.promise)
  handlers.edit = () => write.promise
  const oldLookup = ui.findUnits('first')
  const lostScope = ui.findUnits('second')
  const oldWrite = ui.save()
  assert.equal(ui.saving.value, true)
  rejection.resolve({ success: false, code: 'Pub.Scope' })
  await lostScope
  assertCleared(ui)
  const before = calls.length
  first.resolve(success({ total: 1, items: [unit] }))
  write.resolve(success(product.id))
  await Promise.all([oldLookup, oldWrite])
  assertCleared(ui)
  assert.equal(messages.length, 0)
  assert.equal(calls.length, before)
})

test('PUB-01 delayed scope and detail responses cannot overwrite a later query or reopen a stale form', async () => {
  const { ui, handlers, calls } = fixture()
  const lateScope = deferred()
  handlers.scope = () => lateScope.promise
  const initial = ui.search()
  handlers.scope = () => success(orgA)
  await ui.search()
  lateScope.resolve(success(orgB))
  await initial
  assert.equal(ui.orgId.value, orgA.orgId)
  assert.equal(calls.filter((c) => c.path.endsWith('/page')).length, 1)
  const lateDetail = deferred()
  handlers.detail = () => lateDetail.promise
  const opening = ui.open(product)
  handlers.scope = () => success(orgB)
  await ui.search()
  assertCleared(ui)
  handlers.page = () => success({ total: 0, items: [] })
  await ui.search()
  lateDetail.resolve(success(product))
  await opening
  assert.equal(ui.visible.value, false)
  assert.equal(ui.record.value, undefined)
  assert.equal(ui.orgId.value, orgB.orgId)
  assert.equal(ui.rows.value.length, 0)
  assert.equal(ui.ready.value, true)
})

test('PUB-01 keep-alive leave and unmount discard confirmations, candidates and delayed write results', async () => {
  const { ui, handlers, calls, hooks, messages } = fixture()
  await hooks.mount()
  await hooks.activate()
  assert.equal(calls.length, 2)
  const confirmation = deferred()
  let closed = false
  handlers.confirm = (render) => {
    render({ close: () => (closed = true) })
    return confirmation.promise
  }
  const oldToggle = ui.toggle(product)
  hooks.deactivate()
  assertCleared(ui)
  assert.equal(closed, true)
  await hooks.activate()
  confirmation.resolve(true)
  await oldToggle
  assert.equal(calls.filter((c) => c.method === 'POST').length, 0)
  await ui.open(product)
  await ui.findUnits('0001')
  const write = deferred()
  handlers.edit = () => write.promise
  const inProgress = ui.save()
  hooks.unmount()
  const before = calls.length
  write.resolve(success(product.id))
  await inProgress
  await ui.search()
  assertCleared(ui)
  assert.equal(calls.length, before)
  assert.equal(messages.length, 0)
})

test('PUB-01 a delayed search callback from a closed editor cannot send the old keyword to a new org', async () => {
  const { ui, handlers, calls } = fixture()
  await ui.search()
  await ui.open()
  const previousSearch = ui.remoteUnits.value
  handlers.scope = () => success(orgB)
  await ui.search()
  assertCleared(ui)
  await ui.search()
  await ui.open()
  const before = calls.length
  await previousSearch('旧单位')
  assert.equal(calls.length, before)
  await ui.remoteUnits.value('新单位')
  assert.equal(calls.at(-1).query.keyword, '新单位')
  assert.equal(calls.at(-1).query.expectedOrgId, orgB.orgId)
})

test('PUB-01 logout during a write discards the pending key and ignores a late success, while normal renewal preserves the editor', async () => {
  const { ui, handlers, calls, session, messages } = fixture()
  await ui.search()
  await ui.open(product)
  await ui.findUnits('单位')
  handlers.edit = () => {
    throw new Error('timeout')
  }
  await ui.save()
  session.userInfos.token = 'synthetic-renewal'
  assert.equal(ui.visible.value, true)
  assert.ok(ui.pending.value)
  const delayed = deferred()
  handlers.edit = () => delayed.promise
  const write = ui.save()
  const before = calls.length
  session.userInfos.token = ''
  assertCleared(ui)
  delayed.resolve(success(product.id))
  await write
  assertCleared(ui)
  assert.equal(messages.length, 0)
  assert.equal(calls.length, before)
})

for (const [status, code] of [
  [401, 'P0.Unauthorized'],
  [403, 'P0.Forbidden'],
]) {
  test(`PUB-01 ${code} drops all form data and does not retry a denied operation or recheck a lost session`, async () => {
    const { ui, handlers, calls } = fixture()
    await ui.search()
    await ui.open(product)
    await ui.findUnits('单位')
    handlers.edit = () => {
      throw Object.assign(new Error('refused'), { response: { status, data: { code } } })
    }
    const before = calls.length
    await ui.save()
    await ui.save()
    assertCleared(ui)
    assert.equal(calls.length, before + 1)
  })
}

test('PUB-01 TypeScript rejects missing or numeric expectedOrgId and missing Idempotency-Key on the actual API', () => {
  // 虚拟调用方只在内存中编译。若参数被改为可选，未命中的 @ts-expect-error 会令测试失败。
  const file = fileURLToPath(new URL('./catalog-consumer.ts', import.meta.url))
  const consumer = [
    "import { CatalogApi } from '../src/api/admin/Catalog'",
    'const api = new CatalogApi()',
    "const query = { kind: 'product', page: 1, size: 20, id: '9007199254740993', revision: 1 } as const",
    "const body = { code: '001', name: '样例', spec: '样品', unitId: '9007199254740995' }",
    "const params = { headers: { 'Idempotency-Key': crypto.randomUUID() } }",
    "const bound = { ...query, expectedOrgId: '9007199254741001' }",
    'const trace = (result: { traceId?: string | null }) => result.traceId',
    'api.scope().then(trace)',
  ]
  for (const action of ['page', 'options', 'detail', 'create', 'edit', 'enable', 'disable']) {
    const start = 'api.' + action + '(' + (['create', 'edit'].includes(action) ? 'body, ' : '')
    const write = ['create', 'edit', 'enable', 'disable'].includes(action)
    const end = write ? ', params)' : ')'
    consumer.push(start + 'bound' + end + '.then(trace)')
    consumer.push('// @ts-expect-error expectedOrgId is required', start + 'query' + end)
    consumer.push('// @ts-expect-error expectedOrgId must be a string', start + '{ ...query, expectedOrgId: 1 }' + end)
    if (write) {
      consumer.push('// @ts-expect-error write headers are required', start + 'bound, {})')
      consumer.push('// @ts-expect-error Idempotency-Key is required', start + 'bound, { headers: {} })')
    }
  }
  const options = {
    target: ts.ScriptTarget.ESNext,
    module: ts.ModuleKind.ESNext,
    moduleResolution: ts.ModuleResolutionKind.Bundler,
    skipLibCheck: true,
    strict: true,
    noEmit: true,
    types: [],
  }
  const host = ts.createCompilerHost(options)
  const getSourceFile = host.getSourceFile
  host.getSourceFile = (name, ...args) =>
    host.getCanonicalFileName(name.replaceAll('\\', '/')) === host.getCanonicalFileName(file.replaceAll('\\', '/'))
      ? ts.createSourceFile(name, consumer.join('\n'), options.target)
      : getSourceFile(name, ...args)
  const program = ts.createProgram([file], options, host)
  const caller = program.getSourceFile(file)
  assert.ok(caller)
  const diagnostics = [...program.getSyntacticDiagnostics(caller), ...program.getSemanticDiagnostics(caller)]
  assert.equal(diagnostics.length, 0, ts.formatDiagnostics(diagnostics, host))
})

test('PUB-01 another login in the same org cannot reuse a pending draft or delayed scope', async () => {
  const { ui, hooks, session, calls } = fixture()
  await hooks.mount()
  ui.kind.value = 'unit'
  await ui.open()
  ui.draft.value = { ...unit }
  const before = calls.length
  session.batch = 'B'
  await ui.save()
  assert.equal(calls.length, before)
  assert.equal(ui.visible.value, false)
  assert.equal(ui.rows.value.length, 0)
  const next = fixture()
  const late = deferred()
  next.handlers.scope = () => late.promise
  const result = next.hooks.mount()
  next.session.batch = 'B'
  next.hooks.storage()
  late.resolve(success(orgA))
  await result
  assert.equal(next.calls.length, 1)
  assert.equal(next.ui.rows.value.length, 0)
})
