import type { ReviewCommand, ReviewRow } from '/@/api/unit-review/data-contracts'

type Text = string | null | undefined
const labels: Record<string, string> = {
  Pending: '待补证',
  Submitted: '待复核',
  Reviewed: '已复核',
  Queued: '待重处理',
  Awaiting: '待采用',
  Closed: '已关闭',
  Sale: '销售',
  Return: '退货',
  Reversal: '冲销',
  import: '导入样本',
  propose: '提交建议',
  review: '提交复核',
  queue: '提交重处理',
  replay: '重算本行',
  adopt: '确认关闭',
  convert: '补充换算依据',
  dispose: '合规处置',
  approve: '通过',
  reject: '退回',
  simulate: '模拟采用',
  MissingRule: '缺少有效换算依据',
  SameNameDifferentSpec: '同名异规，须核实独立规格',
  MissingMapping: '无有效商品映射',
  MappingConflict: '商品映射冲突',
  RuleOverlap: '换算规则有效期重叠',
  MissingTime: '缺业务发生时间',
  MissingUnit: '缺原单位',
  MissingSpec: '缺原规格',
  MissingQuantity: '缺原数量',
  ZeroQuantity: '零数量待核',
  NegativeSale: '销售数量为负',
  InvalidAdjustment: '退货或冲销原单不符',
  RoundingPending: '舍入规则未定',
  QuantityRange: '数量超出精度范围',
  UnknownDocument: '未知原单类型',
  MissingEvidence: '来源证据不完整',
  Unpublished: '未取得已发布事实',
  RulePending: '规则待审核',
  InvalidRule: '规则参数无效',
  InvalidMapping: '映射依据不完整',
}

export function label(value: Text) {
  return value ? (labels[value] ?? value) : '—'
}
export const field = (value: Text) => (value == null ? '未提供' : value === '' ? '空字符串' : value)
export const timestamp = (value: Text) => (value ? value.replace('T', ' ').replace(/\.0+Z$/, 'Z') : '时点缺失')

// Quantities stay in their original decimal representation, including signs and significant trailing zeroes.
export function original(row: ReviewRow) {
  return [row.quantity || '缺数量', row.unit || '缺单位'].join(' ')
}

export function comparable(row: ReviewRow) {
  return !row.reason && row.standardQuantity != null && row.standardQuantity !== '' && !!row.standardUnit
}
export function standard(row: ReviewRow) {
  return comparable(row) ? row.standardQuantity + ' ' + row.standardUnit : '不可比'
}

export function tone(status: Text) {
  switch (status) {
    case 'Closed':
      return 'success'
    case 'Pending':
      return 'warning'
    case 'Reviewed':
    case 'Submitted':
    case 'Queued':
    case 'Awaiting':
      return 'primary'
    default:
      return 'info'
  }
}

export type Operation = 'propose' | 'review' | 'queue' | 'replay' | 'adopt'

export function allowed(row: ReviewRow, actions: string[]): Operation | undefined {
  if (!row.id || !Number.isSafeInteger(row.version)) return
  const route: Record<string, Operation> = {
    Pending: 'propose',
    Submitted: 'review',
    Reviewed: 'queue',
    Queued: 'replay',
    Awaiting: 'adopt',
  }
  const operation = route[row.status ?? '']
  if (!operation || !actions.includes(operation)) return
  if (operation === 'review' && row.ownProposal !== false) return
  if (operation === 'adopt' && !row.disposal && !comparable(row)) return
  return operation
}

export function decisions(row: ReviewRow, operation: Operation) {
  switch (operation) {
    case 'propose':
      return row.canSupplement ? ['convert', 'dispose'] : ['dispose']
    case 'review':
      return ['approve', 'reject']
    case 'adopt':
      return [row.disposal ? 'dispose' : 'simulate']
    default:
      return []
  }
}

export function command(
  row: ReviewRow,
  expectedOrgId: string,
  operation: Operation,
  decision: string,
  evidence: string,
  factor: string
): ReviewCommand {
  if (!expectedOrgId || row.orgId !== expectedOrgId || operation !== allowed(row, [operation])) throw Error('当前记录已失效，请重新查询')
  const data: ReviewCommand = { expectedOrgId, id: row.id!, expectedVersion: row.version! }
  const choices = decisions(row, operation)
  if (choices.length) {
    if (!choices.includes(decision)) throw Error('请选择本次办理意见')
    if (!/^TEST-[A-Z0-9][A-Z0-9-]{2,42}$/.test(evidence)) throw Error('证据引用须以 TEST- 加大写字母或数字开头，共 8 至 48 个大写字母、数字或短横线')
    data.evidenceRef = evidence
    data.decision = decision
    if (decision === 'convert') {
      if (!/^[1-9]\d{0,3}$/.test(factor)) throw Error('每箱瓶数须为 1 至 9999 的整数')
      data.factor = factor
    }
  }
  return data
}

export function failure(code: Text) {
  switch (code) {
    case 'A04.Scope':
      return '权限或组织范围已变更，请重新获取授权范围'
    case 'A04.Conflict':
      return '重复请求内容不一致，请先核对当前版本'
    case 'A04.Stale':
      return '原行版本或办理状态已变化，请重新核对'
    case 'A04.Input':
      return '原行、证据引用或换算系数不符合要求，请核对后重试'
    case 'A04.Self':
      return '提报人与复核人须为不同人员'
    case 'A04.Missing':
      return '没有找到可访问的原行，请重新查询'
    case 'A04.Unavailable':
      return '本机核查未启用或上游不可用，请核对服务状态'
    default:
      return '请求失败，请核对登录状态、操作权限及本机服务'
  }
}
