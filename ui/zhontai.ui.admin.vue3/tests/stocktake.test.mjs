import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import test from 'node:test'
import vm from 'node:vm'
import { randomUUID } from 'node:crypto'
import ts from 'typescript'
import { parse } from '@vue/compiler-sfc'
import { ref, shallowRef } from 'vue'

const pageRoot = new URL('../src/views/marketing/stocktake/', import.meta.url)
function load(source, deps = {}) {
  const exports = {}
  const script = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 } }).outputText
  vm.runInNewContext(script, { exports, require: (name) => deps[name], crypto: { randomUUID } })
  return exports
}
const model = load(readFileSync(new URL('model.ts', pageRoot), 'utf8'))
const session = load(readFileSync(new URL('session.ts', pageRoot), 'utf8'))

// Only the network boundary is stubbed in browser-state tests. No changes to production DI or transport.
const success = (data) => ({ success: true, data })
test('A05 rejects stale evidence and failed upstream checks without replaying authorization', async () => {
  for (const [status, code] of [
    [409, 'ST.Authority'],
    [503, 'ST.Upstream'],
  ]) {
    await assert.rejects(
      session.unwrap(Promise.reject({ response: { status, data: { code, traceId: 'lab-17' } } })),
      (e) => e.invalidate && !e.uncertain && e.message.includes(code) && e.message.includes('lab-17')
    )
  }
})

const subject = '900719925474099301'
function screen(client) {
  const source = readFileSync(new URL('index.vue', pageRoot), 'utf8')
  const presentation = parse(source).descriptor.scriptSetup.content
  const silent = () => {}
  const api = {
    scope: async () => success({ orgId: subject, subjectId: '1', actions: ['page', 'create'] }),
    page: async () => success({ items: [], total: 0 }),
    detail: async ({ id }) => success({ task: { id, version: 3, actions: ['detail', 'report'] } }),
    ...client,
  }
  return load(
    presentation +
      '\nexport { scope, detail, drawer, result, busy, failure, retry, reload, load, open, saveReport, savePlan, create, sessionChanged }',
    {
      'vue-router': { useRoute: () => ({ path: '/marketing/stocktake' }) },
      './model': model,
      './session': session,
      '/@/utils/pageLogin': { usePageLogin: () => () => true },
      vue: { ref, shallowRef, onActivated: silent, onMounted: silent, onDeactivated: silent, onBeforeUnmount: silent, watch: silent },
      'element-plus': { ElMessage: { success: silent } },
      '/@/api/stocktake/Stocktake': {
        StocktakeApi: class {
          constructor() {
            return api
          }
        },
      },
      '/@/stores/userInfo': { useUserInfo: () => ({ userInfos: {} }) },
    }
  )
}

test('A05 preserves leading zeros and validates the frozen accounting period and proof reference', () => {
  const plan = model.defaultPlan()
  assert.equal(plan.productCode, '00017')
  assert.match(model.validatePlan(plan), /凭据/)
  plan.evidenceRef = 'TEST-REF-01'
  assert.equal(model.validatePlan(plan), '')
  plan.period = '2026-11'
  assert.match(model.validatePlan(plan), /期间/)
  assert.ok(model.validateEvidence('TEST-REF-00'))
  assert.equal(model.validateEvidence('TEST-REF-99'), '')
})
test('A05 joint snapshots distinguish zero-padded product code, source row, mapping, local verification and adoption', () => {
  for (const [batchId, sourceKey, unitRuleVersion] of [
    ['OLD-01', 'LINE-61', 'A04-OLD-6'],
    ['NEW-01', 'LINE-62', 'SYN-U02'],
  ]) {
    const plan = Object.freeze({ batchId, productCode: '00017' })
    const snapshot = Object.freeze({ sourceInstance: 'SYN-A', sourceKey, mappingVersion: '101', unitRuleVersion, sourceStatus: 'Verified' })
    const facts = model.sourceFacts(plan, snapshot)
    assert.equal(facts.productCode, '00017')
    assert.equal(facts.sourceRow, sourceKey)
    assert.equal(facts.mappingVersion, '101')
    assert.equal(facts.localStatus, '已核实')
    assert.match(facts.adoption, /未确认/)
  }
})
test('A05 legacy snapshots never invent a source row or copy a source key into a missing product code', () => {
  const legacy = Object.freeze({ sourceInstance: 'LAB-NANDA-123', sourceKey: '00018', sourceStatus: 'Pending' })
  const old = model.sourceFacts({ productCode: '00018' }, legacy)
  assert.equal(old.productCode, '00018')
  assert.equal(old.sourceRow, '未单列')
  assert.equal(old.localStatus, '待核')
  assert.equal(old.mappingVersion, '未记录')
  assert.equal(model.sourceFacts(undefined, legacy).sourceRow, '未单列')
  assert.equal(model.sourceFacts(undefined, { sourceKey: 'LINE-63' }).productCode, '未记录')
  assert.equal(model.sourceFacts({ productCode: '00017' }, { sourceKey: '00017' }).sourceRow, '未单列')
})
test('A05 explicit zero is not blank or unreported, and zero must stand alone', () => {
  const blank = model.blankLine()
  const zero = { ...blank, quantity: 0 }
  assert.ok(model.validateLines([blank]))
  assert.equal(model.validateLines([zero]), '')
  assert.match(model.validateLines([zero, { ...blank, quantity: 1 }]), /报零/)
  assert.equal(model.delta(0), '0')
  assert.equal(model.delta(null), '待核')
  assert.equal(model.delta(-1), '-1')
  assert.equal(model.delta(4), '+4')
})
test('A05 batch validation preserves line numbers and never calculates physical count on the client', () => {
  const lines = [
    { mode: 'code', code: 'BOX-01', quantity: 1, unit: '箱' },
    { mode: 'code', quantity: 1 },
  ]
  assert.match(model.validateLines(lines), /第 2 行/)
  assert.match(model.validateLines([{ mode: 'batch', quantity: 1.5 }]), /整数/)
  assert.match(model.validateLines(Array(201).fill(lines[0])), /200/)
  assert.equal(model.validateLines([lines[0], { mode: 'uncoded', unit: '瓶', quantity: 94 }]), '')
  assert.equal(lines[0].quantity, 1)
})
test('A05 viewer pins its original org on reads and rejects empty scope', async () => {
  let seen
  const page = screen({
    page: async (body) => {
      seen = body
      return success({ items: [] })
    },
  })
  await page.reload()
  assert.equal(seen.expectedOrgId, subject)
  const denied = screen({ scope: async () => success({ orgId: subject, actions: ['page'] }) })
  await denied.reload()
  assert.equal(denied.result.value, undefined)
  assert.equal(denied.busy.value, false)
})
test('A05 late list responses cannot repopulate records after a newer request encounters a revocation', async () => {
  let finish
  let call = 0
  const page = screen({
    page: async () => {
      call++
      if (call === 1) return success({ items: [1] })
      if (call === 2)
        return new Promise((done) => {
          finish = done
        })
      return { success: false, code: 'ST.Scope', msg: '授权失效' }
    },
  })
  await page.reload()
  assert.equal(page.result.value.items.length, 1)
  const stale = page.load()
  assert.equal(page.result.value, undefined)
  await page.load()
  finish(success({ items: [2] }))
  await stale
  assert.equal(page.scope.value, undefined)
  assert.equal(page.result.value, undefined)
  assert.match(page.failure.value, /授权/)
})
test('A05 an account switch invalidates even a successful write receipt before it can reopen a drawer', async () => {
  let finish
  const page = screen({
    create: async () =>
      new Promise((done) => {
        finish = done
      }),
  })
  await page.reload()
  page.create()
  page.savePlan(model.defaultPlan())
  page.sessionChanged()
  finish(success({ id: '1' }))
  await new Promise(setImmediate)
  assert.equal(page.drawer.value, false)
  assert.equal(page.scope.value, undefined)
  assert.equal(page.detail.value, undefined)
})
test('A05 timeout retries reuse the exact sent key, original task, version and server organization', async () => {
  const calls = []
  const page = screen({
    report: async (body, options) => {
      calls.push([body, options.headers['Idempotency-Key']])
      if (calls.length === 1) throw Error('untrusted response')
      return success({ id: '72', status: 'accepted' })
    },
  })
  await page.reload()
  await page.open('72')
  page.saveReport({ id: 'wrong', version: 7, expectedOrgId: 'wrong', lines: [{ quantity: 100 }] })
  await new Promise(setImmediate)
  assert.doesNotMatch(page.failure.value, /untrusted/)
  assert.equal(typeof page.retry.value, 'function')
  await page.retry.value()
  assert.equal(calls.length, 2)
  assert.equal(calls[0][0].expectedOrgId, subject)
  assert.equal(calls[0][0].id, '72')
  assert.equal(calls[0][0].version, 3)
  assert.deepEqual(calls[0], calls[1])
  assert.equal(page.retry.value, undefined)
})
test('A05 edits and action changes require fresh keys', () => {
  const key = model.requestKey()
  const row = { expectedOrgId: subject, id: '72', version: 4 }
  const before = key('review', row)
  assert.equal(before, key('review', { ...row }))
  assert.notEqual(before, key('review', { ...row, version: 5 }))
  assert.notEqual(before, key('report', row))
})
test('A05 a stale or inaccessible original discards content, validation errors refer to numbered input rows', async () => {
  for (const code of ['ST.Stale', 'ST.Missing', 'ST.Expired']) {
    await assert.rejects(session.unwrap(Promise.resolve({ code, success: false })), (e) => e.invalidate)
  }
  await assert.rejects(session.unwrap(Promise.reject({ response: { status: 403 } })), (e) => e.invalidate)
  await assert.rejects(
    session.unwrap(Promise.resolve({ code: 'ST.UNRECOGNIZED', msg: 'lines[1].code 未识别' })),
    (e) => !e.invalidate && /第 2 行/.test(e.message)
  )
})

test('A05 preserves actionable fields on HTTP 400 and retries only ambiguous transport or server outcomes', async () => {
  const rejected = (status, code, msg = 'lines[3].code') => session.unwrap(Promise.reject({ response: { status, data: { code, msg } } }))
  await assert.rejects(rejected(400, 'ST.DUPLICATE_ITEM'), (e) => !e.uncertain && !e.invalidate && /第 4 行/.test(e.message))
  await assert.rejects(rejected(409, 'ST.Stale'), (e) => e.invalidate)
  await assert.rejects(rejected(409, 'ST.Busy'), (e) => e.uncertain)
  await assert.rejects(rejected(500, 'ST.Unavailable'), (e) => e.uncertain)
  await assert.rejects(rejected(403, 'ST.Expired'), (e) => e.invalidate && /委托/.test(e.message))
})

test('A05 one-page report refuses changed versions, order and total, and excludes raw identities, codes and evidence', () => {
  const row = {
    id: 'sensitive-id',
    version: 1,
    plan: { productCode: '00017', evidenceRef: 'sensitive-proof' },
    count: { total: 0, physicalIds: ['sensitive-item'] },
  }
  const page = { total: 1, items: [row] }
  const output = model.differenceReport(page, page)
  assert.doesNotMatch(JSON.stringify(output), /sensitive/)
  assert.equal(output[0].商品, '00017')
  assert.equal(output[0].实盘, 0)
  assert.throws(() => model.differenceReport(page, { ...page, total: 2 }))
  assert.throws(() => model.differenceReport(page, { ...page, items: [{ ...row, version: 2 }] }))
  assert.throws(() => model.differenceReport(page, { ...page, items: [{ ...row, id: 'unknown' }] }))
})

test('channel count import keeps leading zeros and rejects malformed batches atomically', () => {
  const header = '方式,样本码,数量,单位\n'
  const line = 'code,BOT-01,1,瓶'
  assert.equal(model.parseBatch(header + line)[0].code, 'BOT-01')
  for (const rows of [line + '\n' + line, 'batch,,1,吨', 'batch,,,瓶', 'code,BOT-01 ,1,瓶', 'code,BOT-01,2,瓶', Array(201).fill(line).join('\n')])
    assert.throws(() => model.parseBatch(header + rows))
  assert.equal(model.parseBatch(header + line).length, 1)
})
