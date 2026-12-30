import {
  CheckInput,
  CreateInput,
  DetailInput,
  ReportInput,
  ResponseStatusData,
  ResultOutputDetailView,
  ResultOutputPageView,
  ResultOutputReceipt,
  ResultOutputScopeView,
  ReviewInput,
  StockPageInput,
} from "./data-contracts";
import { ContentType, HttpClient, RequestParams } from "../admin/http-client";

export class StocktakeApi<
  SecurityDataType = unknown,
> extends HttpClient<SecurityDataType> {
  /**
   * No description
   *
   * @tags stocktake
   * @name Scope
   * @request GET:/api/admin/stocktake/scope
   * @secure
   */
  scope = (params: RequestParams = {}) =>
    this.request<ResultOutputScopeView, ResponseStatusData>({
      path: `/api/admin/stocktake/scope`,
      method: "GET",
      secure: true,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags stocktake
   * @name Page
   * @request POST:/api/admin/stocktake/page
   * @secure
   */
  page = (data: StockPageInput, params: RequestParams = {}) =>
    this.request<ResultOutputPageView, ResponseStatusData>({
      path: `/api/admin/stocktake/page`,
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
   * @tags stocktake
   * @name Detail
   * @request POST:/api/admin/stocktake/detail
   * @secure
   */
  detail = (data: DetailInput, params: RequestParams = {}) =>
    this.request<ResultOutputDetailView, ResponseStatusData>({
      path: `/api/admin/stocktake/detail`,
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
   * @tags stocktake
   * @name Create
   * @request POST:/api/admin/stocktake/create
   * @secure
   */
  create = (
    data: CreateInput,
    params: RequestParams & { headers: { "Idempotency-Key": string } },
  ) =>
    this.request<ResultOutputReceipt, ResponseStatusData>({
      path: `/api/admin/stocktake/create`,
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
   * @tags stocktake
   * @name Report
   * @request POST:/api/admin/stocktake/report
   * @secure
   */
  report = (
    data: ReportInput,
    params: RequestParams & { headers: { "Idempotency-Key": string } },
  ) =>
    this.request<ResultOutputReceipt, ResponseStatusData>({
      path: `/api/admin/stocktake/report`,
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
   * @tags stocktake
   * @name Review
   * @request POST:/api/admin/stocktake/review
   * @secure
   */
  review = (
    data: ReviewInput,
    params: RequestParams & { headers: { "Idempotency-Key": string } },
  ) =>
    this.request<ResultOutputReceipt, ResponseStatusData>({
      path: `/api/admin/stocktake/review`,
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
   * @tags stocktake
   * @name Precheck
   * @request POST:/api/admin/stocktake/precheck
   * @secure
   */
  precheck = (
    data: CheckInput,
    params: RequestParams & { headers: { "Idempotency-Key": string } },
  ) =>
    this.request<ResultOutputReceipt, ResponseStatusData>({
      path: `/api/admin/stocktake/precheck`,
      method: "POST",
      body: data,
      secure: true,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
}
