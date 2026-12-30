import type { DesignConfig, Kind, Row, Status } from '/@/api/marketing/model'

export const kinds: Record<Kind, string> = { template: '模板', plan: '方案', campaign: '活动' }
export const states: Record<Status, string> = { draft: '草稿', pending: '待复核', approved: '候选已冻结' }
export const prizes: Record<string, string> = { cash: '红包', coupon: '奖券', bottle: '再来一瓶' }
export const examples: Record<string, string> = { ...prizes, combo: '常规组合' }
export const samples: Record<string, string> = {
  old: '旧批入选',
  new: '新批对照',
  unknown: '证据缺失',
  archive: '历史识码对照',
  used: '历史已用',
  other: '异组织同码',
  begin: '起点时刻',
  end: '截止时刻',
}
export const materials: Record<string, string> = { spring: '春日新酿', harvest: '秋日丰收' }
export const steps = ['选模板', '定目标', '选商品', '定资格', '配奖励', '配渠道', '配页面', '试算试扫', '发布前检查']
const fields: Record<string, string> = {
  name: '名称',
  enabled: '模板启用',
  status: '办理状态',
  components: '组件',
  start: '开始',
  end: '结束',
  identity: '身份',
  channel: '渠道层级',
  period: '周期',
  participationLimit: '参与上限',
  winLimit: '中奖上限',
  claimLimit: '领取上限',
  claimStart: '领取开始',
  claimEnd: '领取截止',
  redeemStart: '核销开始',
  redeemEnd: '核销截止',
  redeemStore: '核销门店',
  allowReuse: '撤核后复用',
  material: '页面素材',
  materialUntil: '有效期',
  groups: '规则组',
  pools: '奖池',
  targetCount: '目标瓶数',
  unitCents: '单瓶计价',
  channelCents: '终端激励',
  feeBps: '费用率',
  requestedCents: '申请金额',
  availableCents: '当前可用',
  account: '资金账户',
  merchant: '支付商户',
  payer: '费用承担方',
  authorization: '申请依据',
  product: '商品',
  batch: '批次',
  region: '区域',
  roster: '目标清册',
  requireSale: '可信售出',
  priority: '优先级',
  pool: '奖池',
  stack: '叠加',
  stackApproval: '叠加依据',
  key: '编号',
  mode: '方式',
  rounds: '轮次',
  slots: '结果位',
  sealedSlots: '封存位',
  continueOnExhaust: '奖尽续轮',
  missCount: '未中奖名额',
  missValue: '未中奖值',
  prizes: '奖项',
  kind: '类型',
  count: '份数',
  priceCents: '单价',
  value: '权重或基点',
}

export function fieldName(path: string) {
  return path
    .replace(/^(?:config|Config)\./, '')
    .replace(/\[(\d+)\]/g, (_m, n) => ' #' + (Number(n) + 1))
    .replace(/[a-zA-Z]+/g, (key) => fields[key.charAt(0).toLowerCase() + key.slice(1)] ?? key)
    .replaceAll('.', ' / ')
}
export function stepFor(path: string) {
  const key = path.replace(/^config\./i, '').toLowerCase()
  if (/^(template|component)/.test(key)) return 0
  if (/^(start|end|target|name)/.test(key)) return 1
  if (/^group/.test(key)) return 2
  if (/^(period|participation|win|claim|identity)/.test(key)) return 3
  if (/^(channel|redeem|allow)/.test(key)) return 5
  if (key.startsWith('material')) return 6
  return 4
}
export const yuan = (cents: number) => (cents / 100).toLocaleString('zh-CN', { style: 'currency', currency: 'CNY', minimumFractionDigits: 2 })
export const clone = <T>(obj: T): T => JSON.parse(JSON.stringify(obj))
export const ver = (row: Row) => ({ id: row.id, revision: row.revision })
export const templateOf = (c: DesignConfig) => c.components.find((k) => k === 'combo') || c.components.find((k) => k in prizes) || 'cash'
export const productName = (k: string) => (k === 'P17' ? '示例佳酿 · 500 mL  (P17)' : k === 'P18' ? '示例佳酿 · 375 mL  (P18)' : '待选商品')

const values: Record<string, string> = {
  ...examples,
  ...states,
  ...materials,
  poster: '海报',
  member: '会员',
  shop: '门店',
  retail: '零售',
  dealer: '经销商',
  day: '每日',
  campaign: '整场',
  weight: '权重',
  probability: '概率',
  main: '主池',
  extra: '独立池',
  true: '是',
  false: '否',
}
export function diff(original: unknown, latest: unknown, mine: unknown = latest) {
  function flatten(obj: unknown, prefix = '', out: Record<string, string> = {}) {
    if (obj !== null && typeof obj === 'object') {
      for (const [k, v] of Object.entries(obj)) flatten(v, Array.isArray(obj) ? prefix + '[' + k + ']' : prefix ? prefix + '.' + k : k, out)
    } else out[prefix] = prefix.endsWith('Cents') && typeof obj === 'number' ? yuan(obj) : (values[String(obj)] ?? String(obj ?? '—'))
    return out
  }
  const [a, b, c] = [original, latest, mine].map((x) => flatten(x))
  return [...new Set([...Object.keys(a), ...Object.keys(b), ...Object.keys(c)])]
    .filter((k) => a[k] !== b[k] || a[k] !== c[k])
    .map((k) => ({ label: fieldName(k), original: a[k] || '—', latest: b[k] || '—', mine: c[k] || '—' }))
}
export function comparable(row: Row, config: DesignConfig) {
  return { name: row.name, status: row.status, enabled: row.enabled, ...config }
}

// Explicit opt-in only. Restore the sample context without replacing the operator's reward definitions.
export function applyExample(c: DesignConfig, x: DesignConfig) {
  const keys = [
    'start',
    'end',
    'claimStart',
    'claimEnd',
    'redeemStart',
    'redeemEnd',
    'materialUntil',
    'targetCount',
    'unitCents',
    'channelCents',
    'feeBps',
    'requestedCents',
    'availableCents',
    'account',
    'merchant',
    'payer',
    'authorization',
    'redeemStore',
  ] as const
  for (const key of keys) Object.assign(c, { [key]: x[key] })
  c.groups.forEach((g, i) => {
    const fresh = x.groups[i] ?? x.groups[0]
    Object.assign(g, { region: fresh.region, roster: fresh.roster, stack: fresh.stack, stackApproval: fresh.stackApproval })
  })
}
export function expired(until: string | null, now = Date.now()) {
  return until !== null && !(Date.parse(until) > now)
}
export function localTime(value: string) {
  if (!value) return '—'
  return /(?:Z|[+-]\d{2}:\d{2})$/.test(value)
    ? new Date(value).toLocaleString('zh-CN', { timeZone: 'Asia/Shanghai', hour12: false })
    : value.replace('T', ' ').slice(0, 19)
}
