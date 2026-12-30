import assert from 'node:assert/strict'
import { randomUUID } from 'node:crypto'
import { readFileSync } from 'node:fs'
import test from 'node:test'
import vm from 'node:vm'
import ts from 'typescript'
import * as vue from 'vue'
import { parse, compileScript } from '@vue/compiler-sfc'

test('A04 template expressions compile in the page and detail drawer', () => {
  for (const filename of ['index.vue', 'RowDetail.vue']) {
    const source = readFileSync(new URL('../src/views/g1/unit-review/' + filename, import.meta.url), 'utf8')
    const { descriptor, errors } = parse(source, { filename })
    assert.deepEqual(errors, [])
    assert.ok(compileScript(descriptor, { id: 'a04', inlineTemplate: true }).content)
  }
})

function load(name, modules = {}) {
  const source = readFileSync(new URL('../src/views/g1/unit-review/' + name + '.ts', import.meta.url), 'utf8')
  const code = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 } }).outputText
  const exports = {}
  vm.runInNewContext(code, { exports, crypto: { randomUUID }, require: (id) => modules[id] })
  return exports
}
const review = load('review')
const { reviewSession } = load('session', { vue, './review': review, '/@/api/unit-review/UnitReview': {} })

test('A04 generated client limits sensitive inputs to JSON bodies on all ten POST routes', async () => {
  const source = readFileSync(new URL('../src/api/unit-review/UnitReview.ts', import.meta.url), 'utf8')
  const exports = {}
  const js = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 } }).outputText
  class HttpClient {
    request = (options) => options
  }
  vm.runInNewContext(js, { exports, require: () => ({ HttpClient, ContentType: { Json: 'application/json' } }) })
  const client = new exports.UnitReviewApi()
  for (const action of ['scope', 'board', 'detail', 'lookup', 'import', 'propose', 'review', 'queue', 'replay', 'adopt']) {
    const body = { expectedOrgId: '9007199254740997', sourceKey: 'LINE-03' }
    const options = { showErrorMessage: false, headers: { 'Idempotency-Key': randomUUID() } }
    const request = action === 'scope' ? client.scope() : client[action](body, options)
    assert.equal(request.path, '/api/admin/unit-review/' + action)
    assert.equal(request.method, 'POST')
    assert.equal(request.query, undefined)
    if (action === 'scope') assert.equal(request.body, undefined)
    else {
      assert.equal(request.body, body)
      assert.equal(request.type, 'application/json')
      assert.equal(request.headers, options.headers)
      assert.equal(request.showErrorMessage, false)
    }
  }
})
const row = {
  id: '9007199254740995',
  subjectId: '10001',
  orgId: '9007199254740997',
  batchId: 'GAP-01',
  status: 'Pending',
  version: 1,
  canSupplement: true,
  reason: 'MissingRule',
  quantity: '2',
  unit: '箱',
}
const scope = { orgId: row.orgId, subjectId: row.subjectId, actions: ['board', 'detail', 'import', 'propose'] }
const success = (data) => ({ success: true, data })
const api = () => ({
  scope: async () => success(scope),
  board: async () => success({ total: 1, items: [row] }),
  detail: async () => success({ row }),
})
const session = (client) => reviewSession(() => 'one', client)
const propose = () => ({ operation: 'propose', body: review.command(row, row.orgId, 'propose', 'convert', 'TEST-GAP-01', '8') })

test('A04 preserves decimal text, zero and signed documents; absent standards stay incomparable', () => {
  assert.equal(review.original({ quantity: '0', unit: '箱' }), '0 箱')
  assert.equal(review.original({ quantity: '-0.0001', unit: '瓶' }), '-0.0001 瓶')
  assert.equal(review.standard({ standardQuantity: '-12.0000', standardUnit: '瓶' }), '-12.0000 瓶')
  assert.equal(review.standard({ standardQuantity: null, standardUnit: '瓶' }), '不可比')
  assert.equal(review.standard({ ...row, standardQuantity: '0', standardUnit: '瓶' }), '不可比')
  assert.notEqual(review.field(null), review.field(''))
  assert.match(review.label('RuleOverlap'), /重叠/)
})

test('A04 requires eligible operations, another reviewer and an explicit review decision', () => {
  assert.equal(review.allowed(row, ['board']), undefined)
  assert.equal(review.allowed(row, ['propose']), 'propose')
  const submitted = { ...row, status: 'Submitted', ownProposal: false }
  assert.equal(review.allowed({ ...submitted, ownProposal: true }, ['review']), undefined)
  assert.equal(review.allowed({ ...submitted, ownProposal: undefined }, ['review']), undefined)
  assert.throws(() => review.command(submitted, row.orgId, 'review', '', 'TEST-REV-01', ''), /意见/)
  assert.equal(review.command(submitted, row.orgId, 'review', 'reject', 'TEST-REV-01', '').decision, 'reject')
  assert.equal(review.allowed({ ...row, status: 'Closed' }, ['propose', 'adopt']), undefined)
  assert.equal(review.allowed({ ...row, status: 'Awaiting' }, ['adopt']), undefined)
  const disposal = { ...row, status: 'Awaiting', disposal: true }
  assert.throws(() => review.command(disposal, row.orgId, 'adopt', 'simulate', 'TEST-DIS-01', ''), /意见/)
  assert.equal(review.command(disposal, row.orgId, 'adopt', 'dispose', 'TEST-DIS-01', '').decision, 'dispose')
})

test('A04 supplement validates evidence, factor, row and original org; disposal drops stale factors', () => {
  for (const bad of ['0', '01', '-1', '1.1', '1e3', '10000', '']) {
    assert.throws(() => review.command(row, row.orgId, 'propose', 'convert', 'TEST-GAP-01', bad), /每箱/)
  }
  for (const bad of ['TEST-A', 'TEST-ABC\n', 'TEST---1', 'TEST-123_', 'TEST-' + 'A'.repeat(44)]) {
    assert.throws(() => review.command(row, row.orgId, 'propose', 'convert', bad, '8'), /证据/)
  }
  assert.throws(() => review.command(row, 'other', 'propose', 'convert', 'TEST-GAP-01', '8'), /失效/)
  const issue = { ...row, canSupplement: false }
  assert.throws(() => review.command(issue, row.orgId, 'propose', 'convert', 'TEST-GAP-01', '8'))
  assert.equal(review.command(issue, row.orgId, 'propose', 'dispose', 'TEST-GAP-01', '8').factor, undefined)
  assert.equal(propose().body.id, row.id)
  assert.equal(propose().body.expectedVersion, 1)
})

test('A04 scope precedes reads and original org follows filters; empty authorization never loads', async () => {
  const calls = []
  const state = session({
    ...api(),
    scope: async () => {
      calls.push('scope')
      return success(scope)
    },
    board: async (request) => {
      calls.push(request)
      return success({ total: 0, items: [] })
    },
  })
  await state.start()
  state.reason.value = 'MissingRule'
  state.source.value = 'SYN-A'
  state.batch.value = row.batchId
  await state.query(2)
  assert.equal(calls[0], 'scope')
  assert.deepEqual(
    { ...calls[2] },
    { expectedOrgId: row.orgId, reason: 'MissingRule', sourceInstance: 'SYN-A', batchId: row.batchId, page: 2, size: state.size }
  )
  const denied = session({ scope: async () => success({ ...scope, actions: [] }), board: async () => calls.push('bad') })
  await denied.start()
  assert.equal(calls.length, 3)
  assert.match(denied.error.value, /权限/)
})

test('A04 late board cannot repopulate after a newer denial; error bodies are not reflected', async () => {
  const client = api()
  const state = session(client)
  await state.start()
  let finish
  client.board = () =>
    new Promise((resolve) => {
      finish = resolve
    })
  const previous = state.query()
  client.board = async () => ({ success: false, code: 'A04.Scope', msg: 'hidden-input' })
  await state.query()
  finish(success({ items: [row] }))
  await previous
  assert.equal(state.board.value, undefined)
  assert.equal(state.scope.value, undefined)
  assert.match(state.error.value, /权限/)
  assert.doesNotMatch(state.error.value, /hidden-input/)
})

test('A04 clears history on inconsistent origin or changed session during detail', async () => {
  let identity = 'one'
  const client = api()
  const state = reviewSession(() => identity, client)
  await state.start()
  client.detail = async () => success({ row, history: [{ before: { ...row, subjectId: 'other' }, after: row }] })
  await state.open(row.id)
  assert.equal(state.detail.value, undefined)
  assert.equal(state.board.value, undefined)
  await state.start()
  client.detail = async () => {
    identity = 'two'
    return success({ row })
  }
  await state.open(row.id)
  assert.equal(state.detail.value, undefined)
  assert.equal(state.board.value, undefined)
  assert.match(state.error.value, /登录状态/)
})

test('A04 uncertain submit retries the exact request and key; duplicate clicks do not dispatch twice', async () => {
  const calls = []
  const client = api()
  const state = session(client)
  await state.start()
  await state.open(row.id)
  client.propose = async (body, options) => {
    calls.push({ body, key: options.headers['Idempotency-Key'] })
    if (calls.length === 1) throw Error('timeout')
    return success({ affected: 1 })
  }
  await Promise.all([state.submit(propose()), state.submit(propose())])
  assert.equal(calls.length, 1)
  assert.equal(state.canRetry.value, true)
  assert.equal(state.board.value, undefined)
  await state.retry()
  assert.equal(calls.length, 2)
  assert.equal(calls[0].key.length, 36)
  assert.deepEqual(calls[0], calls[1])
  assert.equal(state.canRetry.value, false)
  assert.match(state.receipt.value, /影响 1 行/)
})

test('A04 retry rechecks org, prevents rebinding and is discarded on session invalidation', async () => {
  for (const changed of ['org', 'user', 'permission']) {
    let count = 0
    const client = api()
    const state = session(client)
    await state.start()
    await state.open(row.id)
    client.propose = async () => {
      count++
      throw Error('timeout')
    }
    await state.submit(propose())
    if (changed === 'user') state.invalidate()
    else client.scope = async () => success(changed === 'org' ? { ...scope, orgId: 'other' } : { ...scope, actions: ['board'] })
    await state.retry()
    assert.equal(count, 1)
    assert.equal(state.canRetry.value, false)
    assert.equal(state.scope.value, undefined)
  }
})

test('A04 transitory database failure uses the original mutation, successful receipt never prompts a second write', async () => {
  const client = api()
  const state = session(client)
  const keys = []
  await state.start()
  client.import = async (_, options) => {
    keys.push(options.headers['Idempotency-Key'])
    if (keys.length === 1) return { success: false, code: 'A04.Unavailable' }
    return success({ affected: 15 })
  }
  await state.submit({ operation: 'import', body: { expectedOrgId: row.orgId } })
  assert.equal(state.canRetry.value, true)
  client.board = async () => {
    throw Error('timeout')
  }
  await state.retry()
  assert.equal(keys[0], keys[1])
  assert.match(state.error.value, /成功回执/)
  assert.equal(state.canRetry.value, false)
})

test('A04 expired version or revocation clears the previous original line and all totals', async () => {
  const client = api()
  const state = session(client)
  await state.start()
  await state.open(row.id)
  client.propose = async () => ({ success: false, code: 'A04.Stale' })
  await state.submit(propose())
  assert.match(state.error.value, /版本/)
  assert.equal(state.board.value, undefined)
  assert.equal(state.detail.value, undefined)
  assert.equal(state.canRetry.value, false)
  await state.start()
  client.detail = async () => Promise.reject({ response: { status: 403 } })
  await state.open(row.id)
  assert.match(state.error.value, /权限/)
  assert.equal(state.board.value, undefined)
})
