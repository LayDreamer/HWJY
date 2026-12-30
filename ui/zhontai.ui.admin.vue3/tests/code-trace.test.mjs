import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { randomUUID } from 'node:crypto'
import { parse, compileScript } from '@vue/compiler-sfc'
import * as vue from 'vue'
import ts from 'typescript'

const directory = new URL('../src/views/marketing/codeTrace/', import.meta.url)
function moduleAt(file, imports = {}) {
  let source = readFileSync(new URL(file, directory), 'utf8')
  if (file.endsWith('.vue')) source = compileScript(parse(source, { filename: file }).descriptor, { id: 'test' }).content
  const js = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 } }).outputText
  const exports = {}
  const modules = { vue: { ...vue, onMounted() {}, onBeforeUnmount() {}, onDeactivated() {} }, ...imports }
  Function('exports', 'require', 'crypto', js)(exports, (name) => modules[name] ?? {}, { randomUUID })
  return exports
}
const display = moduleAt('shared/display.ts')
const requests = moduleAt('shared/requests.ts', { '/@/utils/pageLogin': { usePageLogin: () => () => true } })
const tick = () => new Promise((resolve) => setImmediate(resolve))

function mount(file, traceApi, scope) {
  const events = []
  const component = moduleAt(file, {
    '/@/api/codeTrace/client': { traceApi },
    '../shared/requests': requests,
    '../shared/display': display,
  }).default
  const setup = component.setup({ scope }, { emit: (event) => events.push(event), expose() {} })
  return { setup, events }
}

test('识码请求保留原始字符，使用已打开页面的组织和明确时区，立即清空敏感输入', async () => {
  let sent
  const { setup } = mount(
    'trace/TraceReader.vue',
    {
      resolve(input) {
        sent = input
        return { success: true, data: { status: 'Unknown' } }
      },
    },
    { orgId: '9012345678901234567' }
  )
  const sample = '00' + randomUUID().slice(0, 5) + 'Ab '
  setup.raw.value = sample
  setup.occurred.value = '2025-06-01T12:00:00'
  setup.resolve()
  assert.equal(setup.raw.value, '')
  assert.deepEqual(sent, { expectedOrgId: '9012345678901234567', rawCode: sample, occurredAt: '2025-06-01T12:00:00+08:00' })
  await tick()
  assert.equal(setup.result.value.status, 'Unknown')
  setup.reset()
  assert.equal(setup.result.value, undefined)
})

test('客户端只用 JSON POST，查询内容不进 URL，幂等键只用于工单写入', async () => {
  const calls = []
  const { traceApi } = moduleAt('../../../api/codeTrace/client.ts', {
    '../admin/http-client': {
      ContentType: { Json: 'application/json' },
      HttpClient: class {
        request(options) {
          calls.push(options)
        }
      },
    },
  })
  const rawCode = randomUUID()
  traceApi.scope()
  traceApi.resolve({ rawCode })
  traceApi.list({ state: 'Closed' })
  traceApi.detail({ caseId: '1' })
  const key = randomUUID()
  traceApi.execute({ action: 'submit' }, key)
  assert.equal(calls.length, 5)
  for (const call of calls) {
    assert.equal(call.method, 'POST')
    assert.equal(call.query, undefined)
    assert.equal(call.path.includes(rawCode), false)
    assert.equal(call.type, 'application/json')
    assert.equal(call.showErrorMessage, false)
    assert.equal(call.cancelRepeatRequest, false)
  }
  assert.equal(calls[1].body.rawCode, rawCode)
  assert.deepEqual(
    calls.slice(0, 4).map((row) => row.headers),
    [{}, {}, {}, {}]
  )
  assert.equal(calls[4].headers['Idempotency-Key'], key)
})

test('组织、权限变化清空历史结果，迟到响应与异常正文不能重新暴露数据', async () => {
  let expired = 0,
    resolve
  const { load, state, clear } = requests.useRequest(() => expired++)
  await load(async () => ({ success: true, data: ['old'] }))
  const previous = load(
    () =>
      new Promise((done) => {
        resolve = done
      })
  )
  assert.equal(state.data, undefined)
  await load(async () => {
    throw { response: { status: 403, data: { msg: 'do not echo' } } }
  })
  resolve({ success: true, data: ['late'] })
  await previous
  assert.equal(state.data, undefined)
  assert.equal(expired, 1)
  assert.match(state.error, /权限/)
  assert.doesNotMatch(state.error, /echo/)
  const other = load(
    () =>
      new Promise((done) => {
        resolve = done
      })
  )
  clear()
  resolve({ success: true, data: ['old org'] })
  await other
  assert.equal(state.data, undefined)
  assert.equal(state.busy, false)
})

test('历史与当前包装分别计算，撤销边可查但不形成树，循环和断链不丢失已知节点', () => {
  const edge = (parentCodeId, childCodeId, status = 'Active') => ({ parentCodeId, childCodeId, status })
  const graph = {
    rootCodeId: 'b',
    nodes: ['a', 'b', 'c', 'd'].map((codeId) => ({ codeId })),
    edges: [edge('b', 'c'), edge('c', 'b'), edge('c', 'd', 'Revoked'), edge('a', 'c', 'Removed')],
  }
  const rows = display.graphRows(graph)
  assert.equal(new Set(rows.map((r) => r.node.codeId)).size, 4)
  assert.equal(rows.length, 4)
  assert.equal(rows.find((r) => r.node.codeId === 'd').depth, 0)
  assert.equal(display.linked(graph, 'c').length, 4)
  assert.equal(display.linked(graph, 'a')[0].status, 'Removed')
  const old = { ...graph, rootCodeId: 'a', edges: [edge('a', 'c')] }
  assert.equal(display.graphRows(old).find((r) => r.node.codeId === 'c').edge.parentCodeId, 'a')
  assert.equal(rows.find((r) => r.node.codeId === 'c').edge.parentCodeId, 'b')
  assert.equal(display.stamp('2025-06-01T04:00:00Z'), '2025-06-01 12:00:00')
})

test('动作严格取功能权限与服务端原单允许动作的交集，补证与采用回执不能混用', () => {
  assert.deepEqual(display.available({ actions: ['Review', 'submit'] }, { actions: ['review', 'return', 'open'] }), ['review'])
  assert.deepEqual(display.available({ actions: ['Review'] }, { actions: [] }), [])
  assert.deepEqual(display.available({}, { actions: ['review'] }), [])
  assert.equal(display.validEvidence('appeal', 'TEST-REF-XY'), true)
  assert.equal(display.validEvidence('appeal', 'TEST-REF-a'), false)
  assert.equal(display.validEvidence('adopt', 'TEST-REF-XY'), false)
  assert.equal(display.validEvidence('correct', 'TEST-ADOPT-01'), false)
  assert.equal(display.validEvidence('return', 'TEST-REF-XY'), false)
})

test('写入幂等键绑定原组织、动作、原单、版本及凭据内容', () => {
  const key = requests.commandKey()
  const original = { expectedOrgId: '1', caseId: '19', expectedVersion: '8', action: 'supplement', evidenceRef: 'TEST-REF-XY' }
  const id = key(original)
  assert.equal(key({ ...original }), id)
  for (const field of Object.keys(original)) {
    const previous = key(original)
    assert.notEqual(key({ ...original, [field]: 'different' }), previous)
  }
})

test('工单丢失响应按原键重试，成功后重读最新原单，历史回执不得覆盖新结论', async () => {
  const writes = []
  let version = '4'
  const api = {
    detail: ({ caseId }) => ({ success: true, data: { row: { caseId, version, actions: ['supplement'] } } }),
    execute: (body, key) => {
      writes.push({ body, key })
      if (writes.length === 1) throw new Error('connection lost')
      version = '7'
      return { success: true, data: { row: { caseId: '7', version: '5' }, receiptId: 'receipt' } }
    },
  }
  const { setup, events } = mount('cases/CaseSheet.vue', api, { orgId: '01', actions: ['Detail', 'supplement'] })
  setup.show('7')
  await tick()
  setup.choose('supplement')
  setup.evidence.value = 'TEST-REF-ZZ'
  await setup.execute()
  await setup.execute()
  await tick()
  assert.equal(writes.length, 2)
  assert.deepEqual(writes[0], writes[1])
  assert.equal(writes[0].body.expectedVersion, '4')
  assert.equal(writes[0].body.expectedOrgId, '01')
  assert.equal(setup.item.value.version, '7')
  assert.equal(setup.receipt.value, 'receipt')
  assert.equal(setup.evidence.value, '')
  assert.deepEqual(events, ['changed'])
})

test('未授权或失效会话不能从旧页面发出工单操作', async () => {
  let writes = 0
  const api = {
    detail: () => ({ success: false, code: 'CT.Scope' }),
    execute() {
      writes++
    },
  }
  const { setup, events } = mount('cases/CaseSheet.vue', api, { orgId: '02', actions: ['Detail', 'review'] })
  setup.show('2')
  await tick()
  setup.choose('review')
  await setup.execute()
  assert.equal(writes, 0)
  assert.deepEqual(events, ['expire'])
})

test('时点或输入改变后失效旧识别凭据，不能沿上次结果开单', async () => {
  let count = 0
  const api = {
    resolve: () => ({ success: true, data: { status: 'MissingMapping', probeId: randomUUID() } }),
    execute() {
      count++
    },
  }
  const { setup } = mount('trace/TraceReader.vue', api, { orgId: '02', actions: ['Detail', 'open'] })
  setup.raw.value = randomUUID()
  setup.resolve()
  await tick()
  assert.ok(setup.result.value.probeId)
  setup.raw.value = randomUUID()
  assert.equal(setup.result.value, undefined)
  await setup.start()
  setup.resolve()
  await tick()
  assert.ok(setup.result.value.probeId)
  setup.occurred.value = '2026-02-01T10:00:00'
  await setup.start()
  assert.equal(count, 0)
})
test('服务端驳回过期版本后必须先刷新，禁止旧页原样重复写入', async () => {
  let writes = 0
  const api = {
    detail: ({ caseId }) => ({ success: true, data: { row: { caseId, version: String(writes + 1), actions: ['review'] } } }),
    execute() {
      writes++
      return { success: false, code: 'CT.Stale' }
    },
  }
  const { setup } = mount('cases/CaseSheet.vue', api, { orgId: '02', actions: ['Detail', 'review'] })
  setup.show('2')
  await tick()
  setup.choose('review')
  await setup.execute()
  assert.equal(setup.stale.value, true)
  assert.equal(setup.ready.value, false)
  await setup.execute()
  assert.equal(writes, 1)
  setup.reload()
  await tick()
  assert.equal(setup.item.value.version, '2')
  assert.equal(setup.action.value, '')
  assert.equal(setup.stale.value, false)
})
