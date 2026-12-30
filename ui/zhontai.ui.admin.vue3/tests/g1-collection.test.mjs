import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import test from 'node:test'
import vm from 'node:vm'
import ts from 'typescript'
import { randomUUID } from 'node:crypto'

function load(name) {
  const source = readFileSync(new URL('../src/views/g1/shared/' + name + '.ts', import.meta.url), 'utf8')
  const code = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 } }).outputText
  const exports = {}
  vm.runInNewContext(code, {
    exports,
    crypto: { randomUUID },
    require: () => ({ NandaApi: class {}, onDeactivated() {}, onBeforeUnmount() {}, shallowReactive: (state) => state }),
  })
  return exports
}

test('G1 keeps codes, empty states and source time readable', () => {
  const { text, stamp, sourceTitle } = load('display')
  assert.equal(text('000123.'), '000123.')
  assert.equal(text(0), '0')
  assert.equal(text(null), '—')
  assert.equal(stamp('2024-01-01 09:10:11.654321'), '2024-01-01 09:10:11')
  assert.notEqual(sourceTitle('activity'), sourceTitle('product'))
  assert.equal(sourceTitle('other'), '未知来源')
})

test('G1 compares sample calendar days without inventing an outbound timestamp', () => {
  const { sampleDate, fromOutbound } = load('display')
  assert.equal(sampleDate('2026-10-31 00:00:00'), '2026-10-31')
  assert.equal(fromOutbound('2026-10-27 23:59:59', '2026-10-31 00:00:00'), '出库后 4 天')
  assert.equal(fromOutbound(null, '2026-10-31 00:00:00'), '')
  assert.equal(fromOutbound('2026-11-01 00:00:00', '2026-10-31 00:00:00'), '出库前 1 天')
})

test('G1 counts event roles independently and retains excluded candidates', () => {
  const { hit } = load('display')
  const row = { scans: [{}, {}], winners: [{ eligible: false }] }
  assert.equal(hit(row).both, false)
  assert.equal(hit(row).scans, 2)
  row.winners.push({ eligible: true })
  assert.equal(hit(row).candidates, 1)
  assert.equal(hit(row).both, true)
  assert.equal(row.winners.length, 2)
  assert.equal(hit({}).both, false)
})

test('G1 a denied request clears old rows even when an older request completes later', async () => {
  const q = load('requests').useQuery()
  await q.request(async () => ({ success: true, data: ['first'] }))
  assert.deepEqual(q.state.data, ['first'])
  let resolve
  const pending = q.request(
    () =>
      new Promise((done) => {
        resolve = done
      })
  )
  assert.equal(q.state.data, undefined)
  await q.request(() => Promise.reject({ response: { status: 403 } }))
  resolve({ success: true, data: ['late'] })
  await pending
  assert.equal(q.state.data, undefined)
  assert.equal(q.state.busy, false)
  assert.match(q.state.error, /权限/)
  q.clear()
  assert.equal(q.state.error, '')
})

test('G1 mutation retries keep a key only for identical input', () => {
  const options = load('requests').useCommand()
  const key = (body) => options(body).headers['Idempotency-Key']
  const original = { action: 'bind', expectedRevision: '123456789012345678' }
  const first = key(original)
  assert.equal(key({ ...original }), first)
  assert.notEqual(key({ ...original, expectedRevision: '123456789012345679' }), first)
})

test('R2 trace uses a JSON body and unbinding uses effective history', () => {
  const client = readFileSync(new URL('../src/api/g1/Nanda.ts', import.meta.url), 'utf8')
  const method = client.slice(client.indexOf('trace = ('), client.indexOf('issues = ('))
  assert.match(method, /data: TraceFilter/)
  assert.match(method, /method: "POST"/)
  assert.doesNotMatch(method, /query:/)
  const screen = readFileSync(new URL('../src/views/g1/unified/index.vue', import.meta.url), 'utf8')
  assert.match(screen, /history\?\.filter.*!p.until/)
  assert.match(screen, /item.product, activePair/)
})

test('G103 export refuses duplicate keys, version drift, empty pages and changed counts', () => {
  const { exportGuard } = load('display')
  const check = exportGuard('44', 2)
  const first = { round: '44', total: 2, items: [{ id: '3100000001' }] }
  assert.equal(check(first), false)
  assert.throws(() => check(first))
  assert.throws(() => check({ ...first, round: '45' }))
  assert.throws(() => check({ ...first, total: 3 }))
  assert.throws(() => check({ ...first, items: [] }))
  assert.equal(check({ ...first, items: [{ id: '3100000002' }] }), true)
})

test('R1 export counts individual rows across uneven pages', () => {
  const { exportGuard } = load('display')
  const accept = exportGuard('42', 101)
  const items = Array.from({length:100},(_,i)=>({id:String(i+1)}))
  assert.equal(accept({round:'42',total:101,items}),false)
  assert.equal(accept({round:'42',total:101,items:[{id:'101'}]}),true)
})

test('R2 export stops on an approval or authorization revision within the same round', () => {
  const { exportGuard } = load('display')
  const check = exportGuard('42', 2, 'first')
  assert.equal(check({ round: '42', total: 2, stamp: 'first', items: [{ id: '1' }] }), false)
  assert.throws(() => check({ round: '42', total: 2, stamp: 'second', items: [{ id: '2' }] }), /revision/)
})
