import {
  CaseCommand,
  CaseFilter,
  DetailInput,
  ResponseStatusData,
  ResultOutputCaseDetail,
  ResultOutputCasePage,
  ResultOutputIdentification,
  ResultOutputTraceResult,
  ResultOutputTraceScope,
  SceneInput,
  TraceInput,
} from "./data-contracts";
import { ContentType, HttpClient, RequestParams } from "../admin/http-client";

export class CodeTraceApi<
  SecurityDataType = unknown,
> extends HttpClient<SecurityDataType> {
  /**
   * No description
   *
   * @tags CodeTrace
   * @name Scope
   * @request POST:/api/admin/code-trace/scope
   * @secure
   */
  scope = (params: RequestParams = {}) =>
    this.request<ResultOutputTraceScope, ResponseStatusData>({
      path: `/api/admin/code-trace/scope`,
      method: "POST",
      secure: true,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags CodeTrace
   * @name Resolve
   * @request POST:/api/admin/code-trace/resolve
   * @secure
   */
  resolve = (data: TraceInput, params: RequestParams = {}) =>
    this.request<ResultOutputTraceResult, ResponseStatusData>({
      path: `/api/admin/code-trace/resolve`,
      method: "POST",
      body: data,
      secure: true,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags CodeTrace
   * @name Identify
   * @request POST:/api/admin/code-trace/identify
   * @secure
   */
  identify = (data: SceneInput, params: RequestParams = {}) =>
    this.request<ResultOutputIdentification, ResponseStatusData>({
      path: `/api/admin/code-trace/identify`,
      method: "POST",
      body: data,
      secure: true,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags CodeTrace
   * @name List
   * @request POST:/api/admin/code-trace/list
   * @secure
   */
  list = (data: CaseFilter, params: RequestParams = {}) =>
    this.request<ResultOutputCasePage, ResponseStatusData>({
      path: `/api/admin/code-trace/list`,
      method: "POST",
      body: data,
      secure: true,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags CodeTrace
   * @name Detail
   * @request POST:/api/admin/code-trace/detail
   * @secure
   */
  detail = (data: DetailInput, params: RequestParams = {}) =>
    this.request<ResultOutputCaseDetail, ResponseStatusData>({
      path: `/api/admin/code-trace/detail`,
      method: "POST",
      body: data,
      secure: true,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags CodeTrace
   * @name Execute
   * @request POST:/api/admin/code-trace/execute
   * @secure
   */
  execute = (
    data: CaseCommand,
    params: RequestParams & { headers: { "Idempotency-Key": string } },
  ) =>
    this.request<ResultOutputCaseDetail, ResponseStatusData>({
      path: `/api/admin/code-trace/execute`,
      method: "POST",
      body: data,
      secure: true,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
}
