import { HttpClient, ContentType } from '../admin/http-client'
import { unwrap } from '../../views/marketing/stocktake/session'

export type Party = {
  code: string
  name: string
  region: string
  parent: string
  tier: number
  managerId: string
  enabled: boolean
  starts: string
  ends: string
  revision: number
}
export type Entry = {
  doc: string
  kind: string
  party: string
  peer: string
  refDoc: string
  quantity: number
  taskId: string
  actorId: string
  utc: string
  detail?: string
}
export type Balance = { party: string; state: string; peer: string; quantity: number; doc: string }
export type Preview = { eligibleOrders: number; eligibleLines: number; eligibleBottles: number; mode: string; estimate?: number | null; status: string }
export type Results = {
  preview?: Preview
  lines?: OrderDetail[]
  lineCount?: number
  total: number
  parties: Party[]
  events: Entry[]
  balances: Balance[]
  posted?: { stock: number; transit: number; net: number; opened: number; pending: number }
}
export type Scope = { orgId: string; subjectId: string; duty: string; actions: string[] }
export type Scan = { taskId: string; source: string; alias: string; unit: string }
export type MovementLine = { standard?: { productId: string; rule: string; bottles: number }; line: string; taskId: string; version: number; refOrder: string; refLine: string; aliases: string[] }
export type OrderDetail = {
  order: string
  line: string
  doc: string
  kind: string
  refOrder: string
  refLine: string
  taskId: string
  version: number
  dealer: string
  store: string
  standardId: string
  mapping: string
  evidence: string
  available: number
  reviewReason?: string
  warehouse: string
  bin: string
  product: string
  batch: string
  packaging: string
  unitRule: string
  unit: string
  party: string
  peer: string
  actor: string
  at: string
  physical: string[]
  trial?: {
    rule: string
    state: string
    returned: number
    denominator: number
    pointsNumerator: number
    rebateNumerator: number
    used: number
    claimed: boolean
    residual: boolean
    postedReturns: number
    actualDebit: number
  }
}
export type Movement = {
  lines?: MovementLine[]
  buyer?: string
  taskId: string
  doc: string
  kind: string
  party: string
  peer: string
  refDoc: string
  aliases: string[]
  evidence: string
  version: number
}
export type Recognition = {
  mask: string
  source: string
  product: string
  batch: string
  rule: string
  relation: string
  asOf: string
  bottles: number
  physicalRefs: string[]
}
type Query = { line?: string; product?: string; mode?: string; order?: string; bottle?: string; taskId?: string; filter: string; page?: number; size?: number }
type Receipt = { doc: string; quantity: number }
export type Review = {
  more: boolean
  rights: { entry: string; campaign: string; version: number; physical: string; outcome: string; state: string; reason: string }[]
  sale: string
  receipt: string
  task: string
  trial: { sold: number; returned: number; remaining: number; originalPoints: number; pointsNumerator: number; rebateNumerator: number; denominator: number; rule: string; state: string }
  actualPointsDebit: number
  byOrder: number
  byPhysical: number
}
export type Adoption = { origin: string; proof?: string; sourceKey: string; originalVersion: string; after: number; next: number; total: number; revision: string; digest: string; row: string; batch: string; standard?: string; mapping?: string; unitVersion?: string; quantity?: number; unit?: string; disposition: string; reason?: string }
type Actions = {
  batch: [{ after: number; revision?: string; digest?: string; identity: string; subject: string; action: { op: 'batch' | 'page' | 'results' | 'trace'; id: string } }, unknown]
  adopt: [{ after: number; revision?: string; digest?: string; identity: string; subject: string; action: { op: 'adopt'; id: string } }, Adoption[]]
  execute: [{ identity: string; subject: string; sale: string; line?: string; page?: number; action: { op: 'returns' } }, Review]
  scope: [undefined, Scope]
  page: [Query, Results]
  detail: [Query, Entry]
  trace: [Scan, Recognition]
  move: [Movement, Receipt]
  note: [{ variance?: { action: string; original: string }; scan: Scan & { expectedOrgId: string }; reason: string; evidence: string }, Receipt]
  save: [{ party: Party }, Receipt]
}
export function channel<K extends keyof Actions>(action: K, body: (Actions[K][0] & { expectedOrgId?: string }) | undefined, key?: string) {
  return unwrap<Actions[K][1]>(
    new HttpClient().request<{ success: boolean; data: Actions[K][1] }>({
      path: action === 'execute' || action === 'adopt' || action === 'batch' ? '/api/admin/integration/execute' : '/api/admin/channel/' + action,
      method: action === 'scope' ? 'GET' : 'POST',
      secure: true,
      type: ContentType.Json,
      format: 'json',
      body,
      headers: key ? { 'Idempotency-Key': key } : {},
      showErrorMessage: false,
    })
  )
}
