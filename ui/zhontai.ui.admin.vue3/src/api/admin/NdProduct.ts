import { CatalogApi } from './Catalog'
import { ContentType } from './http-client'

export interface Mapping {
  id: string
  job: string
  raw: Record<string, string | number | null>
  digest: string
  name: string
  code: string
  spec: string
  unit: string
  packUnit: string
  factor: number | null
  flags: string
  state: string
  item: string | null
  candidate: string | null
  revision: number
  basis: string
  operator: string
  reviewer: string | null
  effective: string | null
  updated: string
}
export interface Decision {
  id: string
  revision: number
  action: string
  basis: string
  spec: string
  unit: string
  packUnit: string
  factor: number | null
  item: string | null
}
export interface Batch {
  job: string
  run: string
  instance: string
  company: string
  started: string
  ended: string
  published: string
  expected: number
  added: number
  changed: number
  governed: number
  adopted: number
  pending: number
  archived: number
  rejected: number
  issues: number
}
export interface Review {
  revision: number
  action: string
  actor: string
  date: string
  detail: { state: string; basis: string; item: string }
}
type Response<T> = { success: boolean; data?: T }
export class NdApi extends CatalogApi {
  mappings(query: Record<string, string | number>) {
    return this.request<Response<{ run: string; rows: string[]; history: string[]; total: number }>>({
      path: '/api/admin/catalog/ndpage',
      method: 'GET',
      secure: true,
      format: 'json',
      query,
    })
  }
  decide(expectedOrgId: string, body: Decision, key: string) {
    const action = ['approve', 'reject'].includes(body.action) ? 'ndreview' : 'ndsubmit'
    return this.request<Response<string>>({
      path: '/api/admin/catalog/' + action,
      method: 'POST',
      type: ContentType.Json,
      secure: true,
      format: 'json',
      query: { expectedOrgId },
      headers: { 'Idempotency-Key': key },
      body,
    })
  }
}
