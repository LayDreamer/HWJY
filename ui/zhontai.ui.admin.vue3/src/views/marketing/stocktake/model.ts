import type { CountLine, PageView, Plan, Snapshot } from '/@/api/stocktake/data-contracts'

export const cycles = { first: '首盘', month: '月盘', quarter: '季复核', special: '专项' }
export const categories = {
  channel1: '一级渠道',
  channel2: '二级渠道',
  channel3: '三级渠道',
  finished: '厂内成品',
  semi: '半成品',
  material: '包材',
  wip: '在制品',
}
export const statuses = { unreported: '未报', accepted: '已受理', returned: '待补', checked: '已核差', approved: '已核准' }
export const coverage = { included: '已收录', missing: '未收录', pending: '待核', duplicate: '重复', outside: '超范围', zero: '报零' }
export const roles = {
  owner: '本人',
  delegate: '受托人',
  expired: '委托已到期',
  finance: '财务',
  region: '区域复核',
  sales: '业务员辅助',
  warehouse: '仓库录入',
  other: '其他',
}
export const actions = {
  create: '创建任务',
  report: '上报',
  relabel: '补码',
  finance: '财务核差',
  return: '退回补正',
  approve: '区域核准',
  precheck: '期初预检',
}
export const modes = { code: '逐码', batch: '批次', uncoded: '无码' }
export const reasons = ['漏盘', '破损', '在途', '复点', '无码登记', '凭据补正', '补码', '其他待核']
export const warehouses = {
  W01: '截止 100 · 后售 1',
  W02: '截止 17 · 后收 4',
  W03: '账面为零',
  W04: '来源待核',
  W05: '三方差异',
  W06: '权益未清',
  W07: '归属冲突',
  W08: '仅有码数',
  W09: '凭据缺失',
  W10: '南大存量缺失',
  W11: '口径不一',
}

export function label(items: Record<string, string>, key?: string | null) {
  if (!key) return '—'
  return Object.hasOwn(items, key) ? items[key] : key
}

export function delta(value?: number | null) {
  if (value == null) return '待核'
  return value > 0 ? '+' + value : String(value)
}

// Older stand-alone samples put the product code in sourceKey. Their plan and
// snapshot are immutable across revisions, but contain no independent source row.
export function sourceFacts(plan?: Plan, snapshot?: Snapshot) {
  const code = plan?.productCode
  const key = snapshot?.sourceKey
  return {
    productCode: code || '未记录',
    sourceRow: key && key !== code && !snapshot?.sourceInstance?.startsWith('LAB-NANDA-') ? key : '未单列',
    mappingVersion: snapshot?.mappingVersion || '未记录',
    localStatus: snapshot?.sourceStatus === 'Verified' ? '已核实' : '待核',
    // No adoption receipt exists in the v1 stocktake contract. Local verification
    // and even a successful stocktake approval do not establish upstream adoption.
    adoption: '未确认（快照无采用回执）',
  }
}

export function defaultPlan(): Required<Omit<Plan, 'dealer' | 'shop'>> & Pick<Plan, 'dealer' | 'shop'> {
  return {
    cycle: 'first',
    category: 'channel1',
    period: '2026-10',
    scopeVersion: 'V1',
    warehouse: 'W01',
    bin: 'B01',
    productCode: '00017',
    batchId: 'OLD-01',
    cutoff: '2026-10-31T23:59:59+08:00',
    evidenceRef: '',
  }
}

export function validatePlan(plan: Plan) {
  if (!plan.cutoff || !plan.period || !plan.cutoff.startsWith(plan.period + '-')) return '截止点与盘点期间须在同一月'
  if (!plan.scopeVersion) return '请填写范围版本'
  return validateEvidence(plan.evidenceRef)
}

export function validateEvidence(ref?: string | null) {
  return /^TEST-REF-(0[1-9]|[1-9]\d)$/.test(ref ?? '') ? '' : '请填写有效样本凭据引用（TEST-REF-01 至 99）'
}

export type DraftLine = Partial<CountLine>

export function validateLines(lines: DraftLine[]) {
  if (lines.length < 1 || lines.length > 200) return '请录入 1 至 200 行'
  const issues: string[] = []
  for (const [i, line] of lines.entries()) {
    const at = '第 ' + (i + 1) + ' 行'
    if (line.quantity === 0 && lines.length > 1) issues.push(at + '报零须单列')
    if (line.mode === 'code') {
      if (!line.code?.trim()) issues.push(at + '缺少样本码别名')
      if (line.quantity !== 1) issues.push(at + '逐码数量必须为 1')
    }
    if (line.quantity == null || !Number.isInteger(line.quantity) || line.quantity < 0 || line.quantity > 1000000)
      issues.push(at + '数量须为 0 至 1,000,000 的整数')
  }
  return issues.join('，')
}

// Distinguish empty quantity from explicit zero at all times. Unit conversion belongs to A04.
export function blankLine(): DraftLine {
  return { mode: 'batch', quantity: undefined, unit: '瓶' }
}

// Changes of org, task, version, action or body must never reuse a write key.
export function requestKey() {
  let previous = ''
  let key = ''
  return (action: string, body: unknown) => {
    const current = JSON.stringify([action, body])
    if (previous !== current) {
      previous = current
      key = crypto.randomUUID()
    }
    return key
  }
}

// Export exactly one fresh, authorized, unchanged page. Never serialize source objects.
export function differenceReport(shown: PageView, fresh: PageView) {
  const rows = fresh.items ?? []
  if (
    !rows.length ||
    rows.length !== shown.items?.length ||
    shown.total !== fresh.total ||
    new Set(rows.map((row) => row.id)).size !== rows.length ||
    rows.some((row, i) => !row.id || !row.version || shown.items?.[i].id !== row.id || shown.items?.[i].version !== row.version)
  )
    throw Error('The visible page changed')
  return rows.map((row) => ({
    期间: row.plan?.period,
    周期: label(cycles, row.plan?.cycle),
    对象: label(categories, row.plan?.category),
    仓库: row.plan?.warehouse,
    库位: row.plan?.bin,
    商品: row.plan?.productCode,
    批次: row.plan?.batchId,
    范围版本: row.plan?.scopeVersion,
    截止点: row.plan?.cutoff,
    版本: row.version,
    状态: label(statuses, row.status),
    覆盖: label(coverage, row.coverage),
    单位: row.snapshot?.standardUnit,
    账面来源: row.snapshot?.authority,
    账面: row.snapshot?.book ?? null,
    南大: row.snapshot?.nanda ?? null,
    ETS码数: row.snapshot?.etsCodes ?? null,
    ETS可比量: row.snapshot?.etsComparable ?? null,
    南大账面差异: row.comparison?.nandaGap ?? null,
    ETS账面差异: row.comparison?.etsGap ?? null,
    实盘: row.count?.total ?? null,
    账实差异: row.count?.difference ?? null,
    核准: row.approved ?? null,
    截止后收: row.snapshot?.received,
    截止后发: row.snapshot?.shipped,
    后续只读量: row.comparison?.afterCutoff ?? null,
    待核事项: row.comparison?.errors ?? [],
  }))
}

export function parseBatch(text: string): DraftLine[] {
  const rows = text
    .replace(/^\uFEFF/, '')
    .replace(/\r?\n$/, '')
    .split(/\r?\n/)
  if (rows.shift() !== '方式,样本码,数量,单位' || !rows.length || rows.length > 200) throw new Error('请使用模板，单批 1 至 200 行')
  const seen = new Set<string>()
  const parsed = rows.map((row, index) => {
    const [mode, code, qty, unit] = row.split(',')
    const field = '第 ' + (index + 2) + ' 行'
    if (
      row.split(',').length !== 4 ||
      !['batch', 'code', 'uncoded'].includes(mode) ||
      !/^(0|[1-9]\d{0,6})$/.test(qty) ||
      !['箱', '盒', '瓶'].includes(unit) ||
      (mode === 'code' ? !/^(BOT|BOX|PACK)-\d{2,3}$/.test(code) : !!code)
    )
      throw new Error(field + ' 字段、样本码或单位有误')
    const key = code || row
    if (seen.has(key)) throw new Error(field + ' 重复')
    seen.add(key)
    return { mode, code: code || undefined, quantity: Number(qty), unit }
  })
  const error = validateLines(parsed)
  if (error) throw new Error(error)
  return parsed
}
