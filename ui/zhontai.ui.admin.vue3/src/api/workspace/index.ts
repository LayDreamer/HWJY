import { HttpClient, ContentType } from '../admin/http-client'
import { unwrap } from '../../views/marketing/stocktake/session'
import type { Input, Reply, Result } from '../../views/marketing/engagement/session'

export interface Option {
  org: string
  subject: string
  identity: string
  shop: string
  actions: string[]
}
export interface Request {
  expectedOrgId: string
  subject: string
  identity: string
  action: Input
  member?: string
  page?: number
  sale?: string
  line?: string
  bottle?: string
}
function call<T>(path: string, body?: Request, key?: string) {
  return unwrap<T>(
    new HttpClient().request<{ success: boolean; data: T }>({
      path: '/api/admin/integration/' + path,
      method: body ? 'POST' : 'GET',
      secure: true,
      type: ContentType.Json,
      format: 'json',
      body,
      headers: key ? { 'Idempotency-Key': key } : {},
      showErrorMessage: false,
    })
  )
}
export const options = () => call<Option[]>('scope')
export const read = (body: Request) => call<Result>('execute', body, crypto.randomUUID())
export const execute = (body: Request, key: string) => call<Reply>('execute', body, key)
