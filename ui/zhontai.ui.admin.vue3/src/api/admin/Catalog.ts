import type { ResultOutputString } from './data-contracts'
import { ContentType, HttpClient, type RequestParams } from './http-client'

type Result<T> = Omit<ResultOutputString, 'data'> & { data?: T | null; traceId?: string | null }
type Kind = 'unit' | 'product'
type CatalogQuery = { expectedOrgId: string; kind: Kind }
type Search = CatalogQuery & { page: number; size: number; keyword?: string }
type Target = CatalogQuery & { id: string; revision: number }
type WriteParams = RequestParams & { headers: { 'Idempotency-Key': string } }
type Edit = { code: string; name: string; spec: string; unitId: string | null }
type Row = Edit & { id: string; revision: number; enabled: boolean; unitName: string | null }
type Page = { total: number | string; items: Row[] }

// expectedOrgId 取自打开页面时的 scope，仅供服务端校验实时组织是否一致。
export class CatalogApi extends HttpClient {
  scope = (params: RequestParams = {}) =>
    this.request<Result<{ orgId: string; orgName: string }>>({
      path: '/api/admin/catalog/scope',
      method: 'GET',
      secure: true,
      format: 'json',
      ...params,
    })

  page = (query: Search, params: RequestParams = {}) =>
    this.request<Result<Page>>({ path: '/api/admin/catalog/page', method: 'GET', query, secure: true, format: 'json', ...params })

  options = (query: Search, params: RequestParams = {}) =>
    this.request<Result<Page>>({ path: '/api/admin/catalog/options', method: 'GET', query, secure: true, format: 'json', ...params })

  detail = (query: CatalogQuery & { id: string }, params: RequestParams = {}) =>
    this.request<Result<Row>>({ path: '/api/admin/catalog/detail', method: 'GET', query, secure: true, format: 'json', ...params })

  create = (data: Edit, query: CatalogQuery, params: WriteParams) =>
    this.request<Result<string>>({
      path: '/api/admin/catalog/create',
      method: 'POST',
      query,
      body: data,
      type: ContentType.Json,
      secure: true,
      format: 'json',
      ...params,
    })

  edit = (data: Edit, query: Target, params: WriteParams) =>
    this.request<Result<string>>({
      path: '/api/admin/catalog/edit',
      method: 'POST',
      query,
      body: data,
      type: ContentType.Json,
      secure: true,
      format: 'json',
      ...params,
    })

  enable = (query: Target, params: WriteParams) =>
    this.request<Result<string>>({ path: '/api/admin/catalog/enable', method: 'POST', query, secure: true, format: 'json', ...params })

  disable = (query: Target, params: WriteParams) =>
    this.request<Result<string>>({ path: '/api/admin/catalog/disable', method: 'POST', query, secure: true, format: 'json', ...params })
}
