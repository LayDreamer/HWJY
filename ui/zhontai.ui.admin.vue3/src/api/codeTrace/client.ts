import { ContentType, HttpClient } from '../admin/http-client'
import type { TraceScope, TraceInput, TraceResult, CaseCommand, CaseDetail, CasePage, CaseFilter, DetailInput } from './data-contracts'

export interface Reply<T> {
  success?: boolean
  data?: T | null
  code?: string | null
  traceId?: string | null
}

// A per-request client avoids interceptors from other concurrent calls. Never expose request bodies in pending keys or error notifications.
function post<T>(action: 'scope' | 'resolve' | 'list' | 'detail' | 'execute', body?: unknown, key?: string) {
  return new HttpClient().request<Reply<T>>({
    path: '/api/admin/code-trace/' + action,
    method: 'POST',
    secure: true,
    type: ContentType.Json,
    format: 'json',
    showErrorMessage: false,
    cancelRepeatRequest: false,
    headers: key ? { 'Idempotency-Key': key } : {},
    body,
  })
}

export const traceApi = {
  scope: () => post<TraceScope>('scope'),
  resolve: (input: TraceInput) => post<TraceResult>('resolve', input),
  list: (input: CaseFilter) => post<CasePage>('list', input),
  detail: (input: DetailInput) => post<CaseDetail>('detail', input),
  execute: (input: CaseCommand, key: string) => post<CaseDetail>('execute', input, key),
}
