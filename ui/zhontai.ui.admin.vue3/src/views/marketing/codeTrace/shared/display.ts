import type { TraceGraph, TraceNode, TraceEdge, TraceScope, CaseRow } from '/@/api/codeTrace/data-contracts'

type Code = string | null | undefined
export function can(scope: TraceScope, action: string) {
  return scope.actions?.some((candidate) => candidate.toLowerCase() === action.toLowerCase()) ?? false
}

export const stages: Record<string, string> = {
  PendingEvidence: '待补证',
  Investigating: '待核查',
  Reviewing: '待独立复核',
  AwaitingAdoption: '待上游采纳',
  PendingRecheck: '待业务重验',
  Closed: '已结案',
}
export const operations: Record<string, string> = {
  open: '发起核查',
  supplement: '补充证据',
  submit: '提交核查',
  return: '退回补证',
  review: '复核通过',
  adopt: '核对采纳回执',
  recheck: '业务重验',
  correct: '登记原单更正',
  appeal: '发起异议',
}
const labels: Record<string, string> = {
  ...stages,
  ...operations,
  Propose: '建议修正',
  Restrict: '维持限制',
  Unchanged: '未更改',
  Proposed: '已建议修正',
  Adopted: '映射已修正',
  NotStarted: '未开始',
  Pending: '待重验',
  Failed: '重验未通过',
  Passed: '重验通过',
  Corrected: '原单已更正',
  Active: '有效',
  Removed: '已拆换',
  Revoked: '已撤销',
  Future: '尚未生效',
  Identified: '已识别',
  Unknown: '未知码',
  Ambiguous: '归属不唯一',
  Cycle: '关系循环',
  Broken: '关系断链',
  CrossSubject: '主体不符',
  Overlap: '有效期重叠',
  Restricted: '状态受限',
  Stale: '版本过期',
  MissingMapping: '缺少映射',
}
export function label(code: Code, fallback = '—') {
  return code ? (Object.hasOwn(labels, code) ? labels[code] : code) : fallback
}

export function available(scope: TraceScope, row?: CaseRow) {
  return (row?.actions ?? []).filter((action) => action !== 'open' && Object.hasOwn(operations, action) && can(scope, action))
}
export function validEvidence(action: string, ref: string) {
  if (action === 'supplement' || action === 'appeal') return /^TEST-REF-[A-Z0-9]{2,12}$/.test(ref)
  if (action === 'adopt') return ref === 'TEST-ADOPT-01'
  if (action === 'correct') return ref === 'TEST-CORRECT-01'
  return !ref
}

// Show all source and action times in the same timezone, even when visiting from a different one.
export function stamp(iso: Code) {
  if (!iso || !Number.isFinite(Date.parse(iso))) return '—'
  return new Date(Date.parse(iso) + 8 * 3600000).toISOString().slice(0, 19).replace('T', ' ')
}
export function shortId(value: Code) {
  if (!value) return '—'
  return value.length > 6 ? '•••' + value.slice(-4) : value
}

export function graphRows(graph?: TraceGraph) {
  const nodes = new Map<string, TraceNode>()
  const branches = new Map<string, TraceEdge[]>()
  const children = new Set<string>()
  const rows: { node: TraceNode; depth: number; edge?: TraceEdge }[] = []
  for (const n of graph?.nodes ?? []) if (n.codeId) nodes.set(n.codeId, n)
  for (const edge of graph?.edges ?? []) {
    if (edge.status !== 'Active' || !edge.parentCodeId || !edge.childCodeId) continue
    if (!branches.has(edge.parentCodeId)) branches.set(edge.parentCodeId, [])
    branches.get(edge.parentCodeId)!.push(edge)
    children.add(edge.childCodeId)
  }

  // Cycles, shared descendants and detached nodes are visible but never recursed repeatedly.
  // Keep every conflicting edge in the separate relation table.
  const seen = new Set<string>()
  function visit(root: string) {
    const pending: { id: string; depth: number; edge?: TraceEdge }[] = [{ id: root, depth: 0 }]
    while (pending.length) {
      const { id, depth, edge } = pending.pop()!
      const node = nodes.get(id)
      if (!node || seen.has(id)) continue
      seen.add(id)
      rows.push({ node, depth, edge })
      const children = branches.get(id) ?? []
      for (let i = children.length - 1; i >= 0; i--) pending.push({ id: children[i].childCodeId!, depth: depth + 1, edge: children[i] })
    }
  }
  if (graph?.rootCodeId) visit(graph.rootCodeId)
  for (const id of nodes.keys()) if (!children.has(id)) visit(id)
  for (const id of nodes.keys()) if (!seen.has(id)) visit(id)
  return rows
}
export function linked(graph: TraceGraph | undefined, code: string) {
  return (graph?.edges ?? []).filter((edge) => !code || edge.parentCodeId === code || edge.childCodeId === code)
}
