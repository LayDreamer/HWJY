import type { UnitTrace } from '/@/api/g1/data-contracts'

export function text(value?: string | number | null) {
  if (value === '' || value === undefined || value === null) return '—'
  return String(value)
}

export function stamp(value?: string | null) {
  if (!value) return '—'
  return value
    .replace('T', ' ')
    .replace(/\.\d+Z?$/, '')
    .replace(/Z$/, '')
}

// Mock timestamps at midnight represent sample dates, not precise instants.
export function sampleDate(value?: string | null) {
  return stamp(value).replace(/ 00:00:00$/, '')
}

export function fromOutbound(out?: string | null, event?: string | null) {
  const start = Date.parse((out || '').slice(0, 10) + 'T00:00:00Z')
  const end = Date.parse((event || '').slice(0, 10) + 'T00:00:00Z')
  if (!Number.isFinite(start) || !Number.isFinite(end)) return ''
  const days = (end - start) / 86400000
  return days === 0 ? '出库当日' : '出库' + (days < 0 ? '前 ' : '后 ') + Math.abs(days) + ' 天'
}

export function hit(unit: UnitTrace) {
  const scans = unit.scans?.length ?? 0
  const candidates = unit.winners?.filter((w) => w.eligible).length ?? 0
  return { scans, candidates, both: scans > 0 && candidates > 0 }
}

export function status(state?: string | null) {
  const labels: Record<string, string> = {
    Queued: '待领取',
    Leased: '执行中',
    Staged: '已暂存',
    Running: '执行中',
    Failed: '失败',
    Published: '已发布',
    Pending: '待处理',
    Applied: '已处理',
    Done: '已完成',
    Confirmed: '已确认',
    Handled: '待复核',
    Reviewed: '已复核',
    LocalTest: '仅测试',
    Expired: '已失效',
    Superseded: '旧版本',
    Ready: '待执行',
    Quarantined: '已隔离',
    finish: '完成',
    finished: '完成',
  }
  return labels[state ?? ''] ?? text(state)
}
export function sourceTitle(source?: string | null) {
  return source === 'product' ? '商品来源' : source === 'activity' ? '活动来源' : '未知来源'
}

export function exportGuard(round: string, total: number, stamp?: string | null) {
  const seen = new Set<string>()
  return (page: { stamp?: string | null; round?: string | null; total?: number; items?: { id?: string | null }[] | null }) => {
    if (stamp && stamp !== page.stamp) throw Error('revision')
    if (!round || page.round !== round || page.total !== total || !page.items || (!page.items.length && seen.size < total)) throw Error('scope')
    for (const item of page.items) {
      if (!item.id || seen.has(item.id)) throw Error('duplicate')
      seen.add(item.id)
    }
    if (seen.size > total) throw Error('overflow')
    return seen.size === total
  }
}

export function freezeQuery<T extends { round: string }>(input: T, round: string, stamp: string) {
  if (!round || !stamp || (input.round && input.round !== round)) throw Error('revision')
  const query = Object.freeze({ ...input, round })
  const identity = JSON.stringify(query)
  return Object.freeze({
    query,
    stamp,
    matches: (current: T, revision?: string | null) => revision === stamp && JSON.stringify(current) === identity,
  })
}
