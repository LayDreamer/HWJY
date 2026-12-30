import {
  ResponseStatusData,
  ResultOutputReviewBoard,
  ResultOutputReviewDetail,
  ResultOutputReviewReceipt,
  ResultOutputReviewRow,
  ResultOutputReviewScope,
  ReviewCommand,
  ReviewFilter,
  ReviewImport,
  ReviewKey,
  ReviewLookup,
} from "./data-contracts";
import { ContentType, HttpClient, RequestParams } from "../admin/http-client";

export class UnitReviewApi<
  SecurityDataType = unknown,
> extends HttpClient<SecurityDataType> {
  /**
   * No description
   *
   * @tags UnitReview
   * @name Scope
   * @request POST:/api/admin/unit-review/scope
   * @secure
   */
  scope = (params: RequestParams = {}) =>
    this.request<ResultOutputReviewScope, ResponseStatusData>({
      path: `/api/admin/unit-review/scope`,
      method: "POST",
      secure: true,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags UnitReview
   * @name Board
   * @request POST:/api/admin/unit-review/board
   * @secure
   */
  board = (data: ReviewFilter, params: RequestParams = {}) =>
    this.request<ResultOutputReviewBoard, ResponseStatusData>({
      path: `/api/admin/unit-review/board`,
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
   * @tags UnitReview
   * @name Detail
   * @request POST:/api/admin/unit-review/detail
   * @secure
   */
  detail = (data: ReviewKey, params: RequestParams = {}) =>
    this.request<ResultOutputReviewDetail, ResponseStatusData>({
      path: `/api/admin/unit-review/detail`,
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
   * @tags UnitReview
   * @name Lookup
   * @request POST:/api/admin/unit-review/lookup
   * @secure
   */
  lookup = (data: ReviewLookup, params: RequestParams = {}) =>
    this.request<ResultOutputReviewRow, ResponseStatusData>({
      path: `/api/admin/unit-review/lookup`,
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
   * @tags UnitReview
   * @name Import
   * @request POST:/api/admin/unit-review/import
   * @secure
   */
  import = (
    data: ReviewImport,
    params: RequestParams & { headers: { "Idempotency-Key": string } },
  ) =>
    this.request<ResultOutputReviewReceipt, ResponseStatusData>({
      path: `/api/admin/unit-review/import`,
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
   * @tags UnitReview
   * @name Propose
   * @request POST:/api/admin/unit-review/propose
   * @secure
   */
  propose = (
    data: ReviewCommand,
    params: RequestParams & { headers: { "Idempotency-Key": string } },
  ) =>
    this.request<ResultOutputReviewReceipt, ResponseStatusData>({
      path: `/api/admin/unit-review/propose`,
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
   * @tags UnitReview
   * @name Review
   * @request POST:/api/admin/unit-review/review
   * @secure
   */
  review = (
    data: ReviewCommand,
    params: RequestParams & { headers: { "Idempotency-Key": string } },
  ) =>
    this.request<ResultOutputReviewReceipt, ResponseStatusData>({
      path: `/api/admin/unit-review/review`,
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
   * @tags UnitReview
   * @name Queue
   * @request POST:/api/admin/unit-review/queue
   * @secure
   */
  queue = (
    data: ReviewCommand,
    params: RequestParams & { headers: { "Idempotency-Key": string } },
  ) =>
    this.request<ResultOutputReviewReceipt, ResponseStatusData>({
      path: `/api/admin/unit-review/queue`,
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
   * @tags UnitReview
   * @name Replay
   * @request POST:/api/admin/unit-review/replay
   * @secure
   */
  replay = (
    data: ReviewCommand,
    params: RequestParams & { headers: { "Idempotency-Key": string } },
  ) =>
    this.request<ResultOutputReviewReceipt, ResponseStatusData>({
      path: `/api/admin/unit-review/replay`,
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
   * @tags UnitReview
   * @name Adopt
   * @request POST:/api/admin/unit-review/adopt
   * @secure
   */
  adopt = (
    data: ReviewCommand,
    params: RequestParams & { headers: { "Idempotency-Key": string } },
  ) =>
    this.request<ResultOutputReviewReceipt, ResponseStatusData>({
      path: `/api/admin/unit-review/adopt`,
      method: "POST",
      body: data,
      secure: true,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
}
