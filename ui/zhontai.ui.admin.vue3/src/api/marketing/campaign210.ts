import { HttpClient, ContentType } from '../admin/http-client'
export interface DesignPrize {
  kind: string
  count: number
  priceCents: number
  value: number
}
export interface DesignIssue {
  field: string
  code: string
  reason: string
}
export interface MobilePage {
  title: string
  intro: string
  rules: string
  button: string
  reward: string
  material: string
  tips: string[]
  component: string
}
export interface Incentive {
  dealer: number
  shop: number
  extra: number
  reverse: boolean
  amount: number
  tier: string
  condition: string
  range: string
  payer: string
  budget: number
  product: string
}
export interface Offer {
  type: string
  terms: string
  stores: string
  days: number
  exchange: string
}
export interface Selection {
  product: string
  name: string
  spec: string
  unit: string
  unitId: string
  revision: number
  batch: string
  quantity: number
}
export interface CampaignPlan {
  name: string
  play: string
  intro: string
  owner: string
  start: string
  end: string
  region: string
  shops: number
  target: number
  wins: number
  item: Selection | null
  participant: string
  grade: string
  dealer: string
  shop: string
  participationLimit: number
  winLimit: number
  claimLimit: number
  period: string
  legacy: boolean
  history: string
  pending: string
  abnormal: string
  prizes: DesignPrize[]
  miss: number
  cap: number
  budget: number
  offer: Offer
  channel: Incentive
  page: MobilePage
}
export interface CampaignRequest {
  org: string
  op: string
  id: string
  stamp: number
  code: string
  template: string
  templateRev: number
  plan: CampaignPlan | null
  reason: string
  scenario: string
  product: string
  ticket: string
  member: string
  fact: string
  kind: string
  search: string
  state: string
  page: number
  size: number
  from: string
  until: string
  region: string
}
export interface Projection {
  slots: number
  awards: number
  unit: number
  maximum: number
  balance: number
  channel: number
  reverse: number
  gap: number
  available: number | null
  issues: DesignIssue[]
}
export interface CampaignCard {
  id: string
  code: string
  kind: string
  rev: number
  stamp: number
  phase: string
  owner: string
  reviewer: string
  publisher: string
  template: string
  templateRev: number
  plan: CampaignPlan
  updated: string
  templateName: string
  uses: number
  lastUse: string
}
export interface CampaignFact {
  fact: string
  id: string
  code: string
  name: string
  revision: number
  product: string
  spec: string
  batch: string
  source: string
  physical: string
  dealer: string
  shop: string
  member: string
  time: string
  entry: string
  prize: string
  cents: number
  quantity: number
  claimed: boolean
  redeemed: boolean
  paid: boolean
  exception: string
  opened: boolean
  participated: boolean
}
export interface CampaignResult {
  id: string
  stamp: number
  rev: number
  phase: string
  decision: string
  cost: Projection | null
  fact: string
  trace: string
}
export interface CampaignTotals {
  participants: number
  awards: number
  claims: number
  redeemed: number
  paid: number
  occupied: number
  disbursed: number
  remaining: number
  balance: number
  exceptions: number
}
export interface CampaignRow {
  card: CampaignCard
  totals: CampaignTotals
}
export interface TrialMember {
  id: string
  grade: string
}
export interface Allocation {
  product: string
  batch: string
  region: string
  dealer: string
  shop: string
  available: number
  withLegacy: number
}
export interface OpsScope {
  org: string
  actor: string
  actions: string[]
  batches: Allocation[]
  members: TrialMember[]
  scenarios: string[]
}
export interface CampaignList {
  total: number
  rows: CampaignRow[]
  counts: Record<string, number>
}
export interface OpeningList {
  total: number
  rows: CampaignFact[]
}
export interface CampaignEvent {
  actor: string
  time: string
  op: string
  before: string
  after: string
  reason: string
  revision: number
  receipt: CampaignResult
}
export interface CampaignDetail {
  row: CampaignRow
  events: CampaignEvent[]
  versions: CampaignPlan[]
  references: string[]
}

type Result<T> = { success: boolean; data: T; msg?: string; code?: string }
const http = new HttpClient()
export function operations() {
  let last = { body: '', key: '' }
  return async function call<T>(action: string, params?: Partial<CampaignRequest>) {
    const body = JSON.stringify([action, params])
    const write = !['scope', 'list', 'facts', 'detail'].includes(action)
    if (write && last.body !== body) last = { body, key: crypto.randomUUID() }
    const response = await http.request<Result<T>>({
      path: '/api/admin/campaign-ops/' + action,
      method: params ? 'POST' : 'GET',
      body: params,
      secure: true,
      format: 'json',
      type: ContentType.Json,
      showErrorMessage: false,
      headers: write ? { 'Idempotency-Key': last.key } : {},
    })
    if (!response.success) throw new Error(response.msg || response.code || '操作失败')
    if (write) last = { body: '', key: '' }
    return response.data
  }
}
