import {
  AuditInput,
  ChangeInput,
  MapCommand,
  PathInput,
  RebuildInput,
  ResultOutputCenter,
  ResultOutputEvidencePage,
  ResultOutputIssue,
  ResultOutputListDataset,
  ResultOutputListFieldValue,
  ResultOutputPageIssue,
  ResultOutputPageProductRow,
  ResultOutputPageRunInfo,
  ResultOutputPageUnifiedRow,
  ResultOutputPathResult,
  ResultOutputPreviewResult,
  ResultOutputProductDetails,
  ResultOutputRevision,
  ResultOutputRunDetails,
  ResultOutputString,
  ResultOutputTracePage,
  ResultOutputUnifiedDetails,
  ScopeFilter,
  ScopeSetting,
  TaskCommand,
  TraceFilter,
} from "./data-contracts";
import { ContentType, HttpClient, RequestParams } from "../admin/http-client";

export class NandaApi<
  SecurityDataType = unknown,
> extends HttpClient<SecurityDataType> {
  /**
   * No description
   *
   * @tags nanda
   * @name Catalog
   * @request POST:/api/admin/nanda/catalog
   * @secure
   */
  catalog = (params: RequestParams = {}) =>
    this.request<ResultOutputListDataset, any>({
      path: `/api/admin/nanda/catalog`,
      method: "POST",
      secure: true,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags nanda
   * @name Backfill
   * @request POST:/api/admin/nanda/backfill
   * @secure
   */
  backfill = (data: TaskCommand, params: RequestParams = {}) =>
    this.request<ResultOutputString, any>({
      path: `/api/admin/nanda/backfill`,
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
   * @tags nanda
   * @name Board
   * @request POST:/api/admin/nanda/board
   * @secure
   */
  board = (data: ScopeFilter, params: RequestParams = {}) =>
    this.request<ResultOutputCenter, any>({
      path: `/api/admin/nanda/board`,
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
   * @tags nanda
   * @name Browse
   * @request POST:/api/admin/nanda/browse
   * @secure
   */
  browse = (data: ScopeFilter, params: RequestParams = {}) =>
    this.request<ResultOutputEvidencePage, any>({
      path: `/api/admin/nanda/browse`,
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
   * @tags nanda
   * @name Export
   * @request POST:/api/admin/nanda/export
   * @secure
   */
  export = (data: ScopeFilter, params: RequestParams = {}) =>
    this.request<ResultOutputEvidencePage, any>({
      path: `/api/admin/nanda/export`,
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
   * @tags nanda
   * @name Configure
   * @request POST:/api/admin/nanda/configure
   * @secure
   */
  configure = (data: ScopeSetting, params: RequestParams = {}) =>
    this.request<ResultOutputString, any>({
      path: `/api/admin/nanda/configure`,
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
   * @tags nanda
   * @name Dispatch
   * @request POST:/api/admin/nanda/dispatch
   * @secure
   */
  dispatch = (data: TaskCommand, params: RequestParams = {}) =>
    this.request<ResultOutputString, any>({
      path: `/api/admin/nanda/dispatch`,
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
   * @tags nanda
   * @name Replay
   * @request POST:/api/admin/nanda/replay
   * @secure
   */
  replay = (data: TaskCommand, params: RequestParams = {}) =>
    this.request<ResultOutputString, any>({
      path: `/api/admin/nanda/replay`,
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
   * @tags nanda
   * @name Maintain
   * @request POST:/api/admin/nanda/maintain
   * @secure
   */
  maintain = (data: MapCommand, params: RequestParams = {}) =>
    this.request<ResultOutputString, any>({
      path: `/api/admin/nanda/maintain`,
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
   * @tags nanda
   * @name Approve
   * @request POST:/api/admin/nanda/approve
   * @secure
   */
  approve = (data: MapCommand, params: RequestParams = {}) =>
    this.request<ResultOutputString, any>({
      path: `/api/admin/nanda/approve`,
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
   * @tags nanda
   * @name Handle
   * @request POST:/api/admin/nanda/handle
   * @secure
   */
  handle = (data: AuditInput, params: RequestParams = {}) =>
    this.request<ResultOutputString, any>({
      path: `/api/admin/nanda/handle`,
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
   * @tags nanda
   * @name Review
   * @request POST:/api/admin/nanda/review
   * @secure
   */
  review = (data: AuditInput, params: RequestParams = {}) =>
    this.request<ResultOutputString, any>({
      path: `/api/admin/nanda/review`,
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
   * @tags nanda
   * @name Runs
   * @request GET:/api/admin/nanda/runs
   * @secure
   */
  runs = (
    query?: {
      source?: string;
      /**
       * @format int32
       * @default 1
       */
      page?: number;
      /**
       * @format int32
       * @default 20
       */
      size?: number;
    },
    params: RequestParams = {},
  ) =>
    this.request<ResultOutputPageRunInfo, any>({
      path: `/api/admin/nanda/runs`,
      method: "GET",
      query: query,
      secure: true,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags nanda
   * @name Run
   * @request GET:/api/admin/nanda/run
   * @secure
   */
  run = (
    query?: {
      source?: string;
      id?: string;
    },
    params: RequestParams = {},
  ) =>
    this.request<ResultOutputRunDetails, any>({
      path: `/api/admin/nanda/run`,
      method: "GET",
      query: query,
      secure: true,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags nanda
   * @name Products
   * @request GET:/api/admin/nanda/products
   * @secure
   */
  products = (
    query?: {
      source?: string;
      keyword?: string;
      category?: string;
      mapped?: boolean;
      round?: string;
      /**
       * @format int32
       * @default 1
       */
      page?: number;
      /**
       * @format int32
       * @default 20
       */
      size?: number;
    },
    params: RequestParams = {},
  ) =>
    this.request<ResultOutputPageProductRow, any>({
      path: `/api/admin/nanda/products`,
      method: "GET",
      query: query,
      secure: true,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags nanda
   * @name Product
   * @request GET:/api/admin/nanda/product
   * @secure
   */
  product = (
    query?: {
      source?: string;
      id?: string;
      round?: string;
    },
    params: RequestParams = {},
  ) =>
    this.request<ResultOutputProductDetails, any>({
      path: `/api/admin/nanda/product`,
      method: "GET",
      query: query,
      secure: true,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags nanda
   * @name Unified
   * @request GET:/api/admin/nanda/unified
   * @secure
   */
  unified = (
    query?: {
      /**
       * @format int32
       * @default 1
       */
      page?: number;
      /**
       * @format int32
       * @default 20
       */
      size?: number;
    },
    params: RequestParams = {},
  ) =>
    this.request<ResultOutputPageUnifiedRow, any>({
      path: `/api/admin/nanda/unified`,
      method: "GET",
      query: query,
      secure: true,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags nanda
   * @name Detail
   * @request GET:/api/admin/nanda/detail
   * @secure
   */
  detail = (
    query?: {
      id?: string;
      /**
       * @format int32
       * @default 1
       */
      page?: number;
      /**
       * @format int32
       * @default 20
       */
      size?: number;
    },
    params: RequestParams = {},
  ) =>
    this.request<ResultOutputUnifiedDetails, any>({
      path: `/api/admin/nanda/detail`,
      method: "GET",
      query: query,
      secure: true,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags nanda
   * @name Trace
   * @request POST:/api/admin/nanda/trace
   * @secure
   */
  trace = (data: TraceFilter, params: RequestParams = {}) =>
    this.request<ResultOutputTracePage, any>({
      path: `/api/admin/nanda/trace`,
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
   * @tags nanda
   * @name Issues
   * @request GET:/api/admin/nanda/issues
   * @secure
   */
  issues = (
    query?: {
      source?: string;
      version?: string;
      /**
       * @format int32
       * @default 1
       */
      page?: number;
      /**
       * @format int32
       * @default 20
       */
      size?: number;
    },
    params: RequestParams = {},
  ) =>
    this.request<ResultOutputPageIssue, any>({
      path: `/api/admin/nanda/issues`,
      method: "GET",
      query: query,
      secure: true,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags nanda
   * @name Issue
   * @request GET:/api/admin/nanda/issue
   * @secure
   */
  issue = (
    query?: {
      source?: string;
      id?: string;
    },
    params: RequestParams = {},
  ) =>
    this.request<ResultOutputIssue, any>({
      path: `/api/admin/nanda/issue`,
      method: "GET",
      query: query,
      secure: true,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags nanda
   * @name Raw
   * @request GET:/api/admin/nanda/raw
   * @secure
   */
  raw = (
    query?: {
      source?: string;
      version?: string;
      observation?: string;
    },
    params: RequestParams = {},
  ) =>
    this.request<ResultOutputListFieldValue, any>({
      path: `/api/admin/nanda/raw`,
      method: "GET",
      query: query,
      secure: true,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags nanda
   * @name Change
   * @request POST:/api/admin/nanda/change
   * @secure
   */
  change = (data: ChangeInput, params: RequestParams = {}) =>
    this.request<ResultOutputRevision, any>({
      path: `/api/admin/nanda/change`,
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
   * @tags nanda
   * @name Resolve
   * @request POST:/api/admin/nanda/resolve
   * @secure
   */
  resolve = (data: AuditInput, params: RequestParams = {}) =>
    this.request<ResultOutputString, any>({
      path: `/api/admin/nanda/resolve`,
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
   * @tags nanda
   * @name Preview
   * @request POST:/api/admin/nanda/preview
   * @secure
   */
  preview = (data: RebuildInput, params: RequestParams = {}) =>
    this.request<ResultOutputPreviewResult, any>({
      path: `/api/admin/nanda/preview`,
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
   * @tags nanda
   * @name Rebuild
   * @request POST:/api/admin/nanda/rebuild
   * @secure
   */
  rebuild = (data: RebuildInput, params: RequestParams = {}) =>
    this.request<ResultOutputString, any>({
      path: `/api/admin/nanda/rebuild`,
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
   * @tags nanda
   * @name Chain
   * @request POST:/api/admin/nanda/chain
   * @secure
   */
  chain = (data: PathInput, params: RequestParams = {}) =>
    this.request<ResultOutputPathResult, any>({
      path: `/api/admin/nanda/chain`,
      method: "POST",
      body: data,
      secure: true,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
}
