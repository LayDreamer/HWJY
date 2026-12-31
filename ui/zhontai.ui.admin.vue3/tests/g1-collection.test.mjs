import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import test from 'node:test'
import vm from 'node:vm'
import ts from 'typescript'
import { randomUUID } from 'node:crypto'

function load(name, demo) {
  // The CommonJS VM has no Vite transform. Supply only the build-time demo flag.
  const source = readFileSync(new URL('../src/views/g1/shared/' + name + '.ts', import.meta.url), 'utf8')
    .replaceAll('import.meta.env.VITE_HWJY_DEMO', JSON.stringify(demo) ?? 'undefined')
  const code = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 } }).outputText
  const exports = {}
  vm.runInNewContext(code, {
    exports,
    crypto: { randomUUID },
    require: () => ({ NandaApi: class {}, onDeactivated() {}, onBeforeUnmount() {}, shallowReactive: (state) => state }),
  })
  return exports
}

test('G1 uses the standalone routes unless the synthetic demo is explicitly enabled', () => {
  for (const demo of [undefined, '', 'true']) {
    const { pagePath } = load('requests', demo)
    assert.equal(pagePath('center'), '/platform/system/g1-center')
    assert.equal(pagePath('unified'), '/platform/system/g1-unified')
  }
  const { pagePath } = load('requests', 'synthetic-v1')
  assert.equal(pagePath('center'), '/g1/center')
  assert.equal(pagePath('unified'), '/data01/unified')
})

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

test('Data02 binds equal-count exports and mapping to one successful query', () => {
  const { freezeQuery, exportGuard } = load('display')
  const input = { source: 'master', table: 'Product', round: '', keyword: 'red', field: 'name', exceptions: false, historical: false, page: 1, size: 20 }
  const view = freezeQuery(input, '44', 'A')
  assert.ok(view.matches({ ...input, round: '44' }, 'A'))
  for (const edit of [{ round: '45' }, { source: 'other' }, { table: 'Company' }, { keyword: 'blue' }, { field: 'id' },
    { exceptions: true }, { historical: true }, { page: 2 }]) assert.equal(view.matches({ ...view.query, ...edit }, 'A'), false)
  assert.equal(view.matches(view.query, 'B'), false)
  assert.throws(() => freezeQuery({ ...input, round: '45' }, '44', 'A'))
  assert.throws(() => { view.query.round = '45' })
  const red = { stamp: 'A', total: 1, round: '44', items: [{ id: '1' }] }
  const blue = { ...red, stamp: 'B', items: [{ id: '2' }] }
  assert.throws(() => exportGuard('44', 1, view.stamp)(blue), /revision/)
  assert.ok(exportGuard('44', 1, view.stamp)(red))
})

test('Data02 actual center ignores late requests, changed rounds, equal-count filters and obsolete prompts', async () => {
  const vue = await import('vue')
  const api = { board: async () => ({ success: true, data: { objects: [{ table: 'Product' }] } }) }
  const requests = { ...load('requests'), api, can: () => true }
  const prompts = []
  const actions = []
  let exported
  const prompt = () => new Promise(resolve => prompts.push(value => resolve({ value })))
  const center = readFileSync(new URL('../src/views/g1/center/index.vue', import.meta.url), 'utf8').split('<script setup')[1].split('</script>')[0]
  const script = center.slice(center.indexOf('>') + 1) + '\nexport { load, source, round, keyword, tab, tabs, map, list, download }'
  const module = {}
  const js = ts.transpileModule(script, { compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 } }).outputText
  vm.runInNewContext(js, {
    exports: module,
    TextEncoder, Blob, URL, setTimeout: () => {},
    document: { createElement: () => ({ click: () => actions.push('download') }) },
    require: name => ({
      vue: { ...vue, onMounted() {} },
      'element-plus': { ElMessageBox: { prompt }, ElMessage: { warning() {}, error() {}, success() {} } },
      '../shared/requests': requests, '../shared/display': load('display'),
    })[name] ?? {},
  })
  const reply = (round, id = '1') => ({ success: true, data: { round, total: 1, stamp: 'scope.' + round, items: [{ id, observation: '7' }] } })
  const { load: refresh, source, round, keyword, tab, tabs, map, list, download } = module
  source.value = 'master'
  tab.value = tabs[3]
  let late
  api.browse = () => new Promise(resolve => { late = resolve })
  const a = refresh(1)
  while (!late) await new Promise(resolve => setImmediate(resolve))
  round.value = '44'
  api.browse = async () => reply('44')
  await refresh(1)
  late(reply('43'))
  await a
  const row = list.state.data.items[0]
  assert.equal(round.value, '44')
  round.value = '45'
  await map(row)
  assert.equal(prompts.length, 0)
  round.value = '44'
  await refresh(1)
  const stale = map(row)
  source.value = 'other'
  prompts.shift()('CHECK')
  await stale
  assert.equal(prompts.length, 0)
  source.value = 'master'
  await refresh(1)
  api.export = async () => { exported = true; return reply('44', '2') }
  keyword.value = 'different'
  await download()
  assert.equal(exported, undefined)
  await refresh(1)
  api.maintain = async (command, options) => {
    assert.equal(command.round, '44')
    assert.equal(options.headers['X-G1-View'], 'scope.7')
    actions.push('map')
    return { success: true }
  }
  const valid = map(list.state.data.items[0])
  prompts.shift()('CHECK')
  await new Promise(resolve => setImmediate(resolve))
  prompts.shift()('TEST-01')
  await valid
  assert.deepEqual(actions, ['map'])
})
