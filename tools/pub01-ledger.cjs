// Only used by the isolated PUB-01 browser acceptance. Never persist request bodies, keys or raw rows.
const { createHash } = require('node:crypto')
const { spawn } = require('node:child_process')
const { setTimeout: delay } = require('node:timers/promises')
const assert = require('node:assert/strict')

const A = '726122930110001', B = '726122930110002'
const actors = { pubalpha: '726122930120001', pubbeta: '726122930120002', pubview: '726122930120003', pubnone: '726122930120004' }
const sha = value => createHash('sha256').update(value).digest('hex').toUpperCase()
const positive = value => typeof value === 'string' && /^[1-9]\d*$/.test(value)

// Match the DTO property order and System.Text.Json escaping used for these synthetic values.
function digest({ query, body }) {
  const input = body ? { Code: body.code, Name: body.name, Spec: body.spec, UnitId: body.unitId } : null
  return sha(JSON.stringify({ kind: query.kind, id: query.id || null, revision: Number(query.revision || 0), input })
    .replace(/[^\x20-\x7e]|[<>&'+]/g, c => '\\u' + c.charCodeAt(0).toString(16).toUpperCase().padStart(4, '0')))
}

function createLedger(sql, check) {
  const writes = []
  function record(name, action, query, body, key, result) {
    const actor = actors[name]
    assert.ok(actor && ['create', 'edit', 'enable', 'disable'].includes(action))
    assert.ok(typeof result?.success === 'boolean')
    const requestId = sha(['pub01-r1', '0', actor, action, (key || '').toLowerCase()].join('/'))
    writes.push({ actor, action, query, body, requestId, success: result.success, id: result.data })
  }
  function fromUi(name, request, result) {
    const url = new URL(request.url())
    const key = request.headers()['idempotency-key']
    assert.ok(/^[\da-f-]{36}$/i.test(key))
    assert.equal(url.searchParams.getAll('expectedOrgId').length, 1)
    record(name, url.pathname.split('/').pop(), Object.fromEntries(url.searchParams), request.postDataJSON(), key, result)
  }
  function fingerprint() {
    return sha(sql('START TRANSACTION WITH CONSISTENT SNAPSHOT, READ ONLY; SELECT * FROM pub_catalog_item ORDER BY Id; SELECT * FROM pub_catalog_audit ORDER BY RequestId; COMMIT;'))
  }
  const rows = query => {
    const data = sql(query)
    return data ? data.split(/\r?\n/).map(row => row.split('\t')) : []
  }
  function reconcile(phase, count) {
    const accepted = new Map(), failures = writes.filter(w => !w.success)
    let replays = 0
    for (const write of writes.filter(w => w.success)) {
      const { id, query, actor, requestId, action } = write
      assert.ok(positive(id) && (action === 'create' || id === query.id))
      assert.ok([actors.pubalpha, actors.pubbeta].includes(actor))
      assert.equal(query.expectedOrgId, actor === actors.pubalpha ? A : B)
      if (accepted.has(requestId)) {
        const old = accepted.get(requestId)
        assert.ok(id === old.id && digest(write) === digest(old) && query.expectedOrgId === old.query.expectedOrgId)
        replays++
      } else accepted.set(requestId, write)
    }
    // Read all items and all receipts. No per-test ID list or success-dependent SQL filtering.
    const items = rows('SELECT Id, SubjectId, OrgId, Kind, Code, Name, Spec, IFNULL(UnitId,0), Enabled+0, Revision, IsDeleted+0, CreatedUserId, IFNULL(ModifiedUserId,0) FROM pub_catalog_item ORDER BY Id')
    const receipts = rows('SELECT RequestId, Digest, SubjectId, OrgId, ActorId, ItemId, Kind, Operation, Revision, OccurredUtc IS NOT NULL FROM pub_catalog_audit ORDER BY ItemId, Revision')
    const seen = new Set(), expected = new Map()
    for (const [key, hash, subject, org, actor, id, kind, operation, version, timed] of receipts) {
      const match = accepted.get(key)
      assert.ok(match && !seen.has(key), 'unexpected receipt')
      seen.add(key)
      assert.ok(match.id === id && match.action === operation && match.actor === actor && timed === '1')
      assert.ok(subject === '0' && org === match.query.expectedOrgId && match.query.kind === kind && digest(match) === hash)
      const revision = Number(version)
      assert.equal(revision, Number(match.query.revision || 0) + 1)
      const last = expected.get(id)
      assert.equal((last?.revision || 0) + 1, revision)
      assert.equal(!last, operation === 'create')
      if (last) assert.ok(last.org === org && last.kind === kind && last.enabled === (operation !== 'enable'))
      expected.set(id, { org, kind, revision, actor, owner: last?.owner || actor, enabled: operation !== 'disable', data: match.body || last.data })
    }
    assert.ok(items.length === count && expected.size === count && seen.size === accepted.size)
    for (const [id, subject, org, kind, code, name, spec, unit, enabled, version, deleted, owner, modifier] of items) {
      const row = expected.get(id)
      assert.ok(row && subject === '0' && org === row.org && kind === row.kind && deleted === '0')
      assert.ok(Number(version) === row.revision && Number(enabled) === Number(row.enabled))
      assert.ok(owner === row.owner && modifier === (row.revision > 1 ? row.actor : '0'))
      assert.ok(code === row.data.code && name === row.data.name && spec === row.data.spec && unit === (row.data.unitId || '0'))
      if (kind === 'product') {
        const ref = expected.get(unit)
        assert.ok(ref && ref.kind === 'unit' && ref.org === org && (!row.enabled || ref.enabled))
      } else assert.equal(unit, '0')
    }
    const revisions = items.reduce((total, row) => total + Number(row[9]), 0)
    check(phase + ' full inventory and per-version receipts', revisions === receipts.length, {
      items: items.length, receipts: receipts.length, revisions, uniqueCommands: accepted.size,
      rejected: failures.length, replays, allFieldsSha256: fingerprint(),
      byOrg: [A, B].map((org, index) => ({ org: index ? 'B' : 'A', rows: items.filter(row => row[2] === org).length,
        receipts: receipts.filter(row => row[3] === org).length }))
    })
    // Failed attempts include rejected reuses of successful keys. Separate them from failed-only keys.
    const failedKeys = new Set(failures.map(w => w.requestId))
    const failedOnly = [...failedKeys].filter(key => !accepted.has(key))
    const shared = [...failedKeys].filter(key => accepted.has(key))
    const residue = failedOnly.length ? Number(sql('SELECT COUNT(*) FROM pub_catalog_audit WHERE RequestId IN (' +
      failedOnly.map(key => "'" + key + "'").join(',') + ')')) : 0
    const sharedIntact = shared.every(key => {
      const original = accepted.get(key)
      const matches = receipts.filter(row => row[0] === key)
      return matches.length === 1 && matches[0][1] === digest(original) &&
        matches[0][3] === original.query.expectedOrgId && matches[0][5] === original.id
    })
    check(phase + ' no failed command residue', residue === 0 && sharedIntact, {
      failedOnlyKeys: failedOnly.length, unexpectedReceipts: residue, sharedKeys: shared.length, sharedIntact
    })
    return { records: items.length, revisions, events: receipts.length, replays }
  }
  return { record, fromUi, fingerprint, reconcile }
}

// Both HTTP commands run while an independent transaction holds the unit row.
// Observe two distinct InnoDB waiters before releasing it, then assert the actual winner.
async function contend(trial, sql, unit, first, second) {
  assert.ok(positive(unit))
  const proc = spawn('docker', ['exec', '-i', trial.id, 'bash', '/opt/hwjy/mysql-local.sh', '--unbuffered', '-N', '-B', 'admincore_host'],
    { stdio: ['pipe', 'pipe', 'ignore'], windowsHide: true })
  const exit = new Promise(resolve => proc.once('close', resolve))
  let locked = false
  proc.stdout.on('data', data => { if (data.toString().includes('HELD')) locked = true })
  proc.stdin.on('error', () => {})
  async function until(condition) {
    const deadline = Date.now() + 12000
    while (!condition()) {
      if (Date.now() >= deadline || proc.exitCode !== null) throw Error('lock order was not observed')
      await delay(35)
    }
  }
  const waiting = () => Number(sql("SELECT COUNT(DISTINCT w.REQUESTING_THREAD_ID) FROM performance_schema.data_lock_waits w JOIN performance_schema.data_locks l ON l.ENGINE_LOCK_ID=w.REQUESTING_ENGINE_LOCK_ID WHERE l.OBJECT_SCHEMA=DATABASE() AND l.OBJECT_NAME='pub_catalog_item' AND l.INDEX_NAME='PRIMARY' AND l.LOCK_DATA='" + unit + "'"))
  // A primary-org update must not overtake either transaction after access was resolved.
  const actorsLocked = () => Number(sql(
    "SELECT COUNT(DISTINCT w.REQUESTING_THREAD_ID) FROM performance_schema.data_lock_waits w " +
    "JOIN performance_schema.data_locks l ON l.ENGINE_LOCK_ID=w.REQUESTING_ENGINE_LOCK_ID " +
    "JOIN performance_schema.data_locks u ON u.THREAD_ID=w.REQUESTING_THREAD_ID " +
    "WHERE l.OBJECT_SCHEMA=DATABASE() AND l.OBJECT_NAME='pub_catalog_item' AND l.INDEX_NAME='PRIMARY' AND l.LOCK_DATA='" + unit + "' " +
    "AND u.OBJECT_SCHEMA=DATABASE() AND u.OBJECT_NAME='base_user' AND u.INDEX_NAME='PRIMARY' " +
    "AND u.LOCK_STATUS='GRANTED' AND u.LOCK_MODE LIKE 'S%' AND u.LOCK_DATA='" + actors.pubbeta + "'"))
  const requests = []
  let waiters, identityLocks
  try {
    proc.stdin.write("START TRANSACTION; SELECT 'HELD' FROM pub_catalog_item WHERE Id=" + unit + ' FOR UPDATE;\n')
    await until(() => locked)
    requests.push(first())
    await until(() => waiting() === 1)
    requests.push(second())
    await until(() => (waiters = waiting()) === 2)
    identityLocks = actorsLocked()
    assert.equal(identityLocks, 2)
  } finally {
    proc.stdin.end('ROLLBACK;\n')
    assert.equal(await exit, 0)
    await Promise.allSettled(requests)
  }
  return { responses: await Promise.all(requests), waiters, identityLocks }
}

module.exports = { A, B, actors, createLedger, contend }
