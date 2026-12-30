import {
  DesignAuthorization,
  DesignEdit,
  DesignInbox,
  DesignPreview,
  DesignQuery,
  DesignReview,
  DesignSearch,
  DesignTrial,
  ResponseStatusData,
  ResultOutputDesignDetails,
  ResultOutputDesignInvitationArray,
  ResultOutputDesignPage,
  ResultOutputDesignReceipt,
  ResultOutputDesignScope,
  ResultOutputPreviewPage,
  ResultOutputTrialResult,
} from "./data-contracts";
import { ContentType, HttpClient, RequestParams } from "../admin/http-client";

export class CampaignDesignApi<
  SecurityDataType = unknown,
> extends HttpClient<SecurityDataType> {
  /**
   * @description 仅限本机合成演练。要求 api:admin:campaign-design:scope 及当前主组织范围。检查 HTTP 状态和 success。失败保留 code、msg、traceId。P0.Validation 类型或格式错误，M02.Invalid 配置或命令不合法，M02.Stale 版本冲突，M02.Storage 存储失败。
   *
   * @tags campaign-design
   * @name Scope
   * @request GET:/api/admin/campaign-design/scope
   * @secure
   */
  scope = (params: RequestParams = {}) =>
    this.request<ResultOutputDesignScope, ResponseStatusData>({
      path: `/api/admin/campaign-design/scope`,
      method: "GET",
      secure: true,
      format: "json",
      ...params,
    });
  /**
   * @description 仅限本机合成演练。要求 api:admin:campaign-design:list 及当前主组织范围。检查 HTTP 状态和 success。失败保留 code、msg、traceId。P0.Validation 类型或格式错误，M02.Invalid 配置或命令不合法，M02.Stale 版本冲突，M02.Storage 存储失败。
   *
   * @tags campaign-design
   * @name List
   * @request POST:/api/admin/campaign-design/list
   * @secure
   */
  list = (data: DesignSearch, params: RequestParams = {}) =>
    this.request<ResultOutputDesignPage, ResponseStatusData>({
      path: `/api/admin/campaign-design/list`,
      method: "POST",
      body: data,
      secure: true,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
  /**
   * @description 仅限本机合成演练。要求 api:admin:campaign-design:detail 及当前主组织范围。检查 HTTP 状态和 success。失败保留 code、msg、traceId。P0.Validation 类型或格式错误，M02.Invalid 配置或命令不合法，M02.Stale 版本冲突，M02.Storage 存储失败。
   *
   * @tags campaign-design
   * @name Detail
   * @request POST:/api/admin/campaign-design/detail
   * @secure
   */
  detail = (data: DesignQuery, params: RequestParams = {}) =>
    this.request<ResultOutputDesignDetails, ResponseStatusData>({
      path: `/api/admin/campaign-design/detail`,
      method: "POST",
      body: data,
      secure: true,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
  /**
   * @description 仅限本机合成演练。要求 api:admin:campaign-design:trial 及当前主组织范围。检查 HTTP 状态和 success。失败保留 code、msg、traceId。P0.Validation 类型或格式错误，M02.Invalid 配置或命令不合法，M02.Stale 版本冲突，M02.Storage 存储失败。
   *
   * @tags campaign-design
   * @name Trial
   * @request POST:/api/admin/campaign-design/trial
   * @secure
   */
  trial = (data: DesignTrial, params: RequestParams = {}) =>
    this.request<ResultOutputTrialResult, ResponseStatusData>({
      path: `/api/admin/campaign-design/trial`,
      method: "POST",
      body: data,
      secure: true,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
  /**
   * @description 仅限本机合成演练。要求 api:admin:campaign-design:edit 及当前主组织范围。检查 HTTP 状态和 success。失败保留 code、msg、traceId。P0.Validation 类型或格式错误，M02.Invalid 配置或命令不合法，M02.Stale 版本冲突，M02.Storage 存储失败。M02.Key 请求键缺失或无效，M02.Conflict 同键异内容。
   *
   * @tags campaign-design
   * @name Edit
   * @request POST:/api/admin/campaign-design/edit
   * @secure
   */
  edit = (
    data: DesignEdit,
    params: RequestParams & { headers: { "Idempotency-Key": string } },
  ) =>
    this.request<ResultOutputDesignReceipt, ResponseStatusData>({
      path: `/api/admin/campaign-design/edit`,
      method: "POST",
      body: data,
      secure: true,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
  /**
   * @description 仅限本机合成演练。要求 api:admin:campaign-design:review 及当前主组织范围。检查 HTTP 状态和 success。失败保留 code、msg、traceId。P0.Validation 类型或格式错误，M02.Invalid 配置或命令不合法，M02.Stale 版本冲突，M02.Storage 存储失败。M02.Key 请求键缺失或无效，M02.Conflict 同键异内容。
   *
   * @tags campaign-design
   * @name Review
   * @request POST:/api/admin/campaign-design/review
   * @secure
   */
  review = (
    data: DesignReview,
    params: RequestParams & { headers: { "Idempotency-Key": string } },
  ) =>
    this.request<ResultOutputDesignReceipt, ResponseStatusData>({
      path: `/api/admin/campaign-design/review`,
      method: "POST",
      body: data,
      secure: true,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
  /**
   * @description 仅限本机合成演练。要求 api:admin:campaign-design:authorize 及当前主组织范围。检查 HTTP 状态和 success。失败保留 code、msg、traceId。P0.Validation 类型或格式错误，M02.Invalid 配置或命令不合法，M02.Stale 版本冲突，M02.Storage 存储失败。M02.Key 请求键缺失或无效，M02.Conflict 同键异内容。
   *
   * @tags campaign-design
   * @name Authorize
   * @request POST:/api/admin/campaign-design/authorize
   * @secure
   */
  authorize = (
    data: DesignAuthorization,
    params: RequestParams & { headers: { "Idempotency-Key": string } },
  ) =>
    this.request<ResultOutputDesignReceipt, ResponseStatusData>({
      path: `/api/admin/campaign-design/authorize`,
      method: "POST",
      body: data,
      secure: true,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
  /**
   * @description 仅限本机合成演练。要求 api:admin:campaign-design:inbox 及当前主组织范围。检查 HTTP 状态和 success。失败保留 code、msg、traceId。P0.Validation 类型或格式错误，M02.Invalid 配置或命令不合法，M02.Stale 版本冲突，M02.Storage 存储失败。
   *
   * @tags campaign-design
   * @name Inbox
   * @request POST:/api/admin/campaign-design/inbox
   * @secure
   */
  inbox = (data: DesignInbox, params: RequestParams = {}) =>
    this.request<ResultOutputDesignInvitationArray, ResponseStatusData>({
      path: `/api/admin/campaign-design/inbox`,
      method: "POST",
      body: data,
      secure: true,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
  /**
   * @description 仅限本机合成演练。要求 api:admin:campaign-design:preview 及当前主组织范围。检查 HTTP 状态和 success。失败保留 code、msg、traceId。P0.Validation 类型或格式错误，M02.Invalid 配置或命令不合法，M02.Stale 版本冲突，M02.Storage 存储失败。M02.Expired 授权或版本失效。
   *
   * @tags campaign-design
   * @name Preview
   * @request POST:/api/admin/campaign-design/preview
   * @secure
   */
  preview = (data: DesignPreview, params: RequestParams = {}) =>
    this.request<ResultOutputPreviewPage, ResponseStatusData>({
      path: `/api/admin/campaign-design/preview`,
      method: "POST",
      body: data,
      secure: true,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
}
