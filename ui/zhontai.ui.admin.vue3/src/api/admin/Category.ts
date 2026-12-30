/* eslint-disable */
/* tslint:disable */
// @ts-nocheck
/*
 * ---------------------------------------------------------------
 * ## THIS FILE WAS GENERATED VIA SWAGGER-TYPESCRIPT-API        ##
 * ##                                                           ##
 * ## AUTHOR: acacode                                           ##
 * ## SOURCE: https://github.com/acacode/swagger-typescript-api ##
 * ---------------------------------------------------------------
 */

import { CategoryEdit, ResultOutputCategoryPage, ResultOutputCategoryRow, ResultOutputString } from './data-contracts'
import { ContentType, HttpClient, RequestParams } from './http-client'

export class CategoryApi<SecurityDataType = unknown> extends HttpClient<SecurityDataType> {
  /**
   * No description
   *
   * @tags category
   * @name GetPage
   * @request GET:/api/admin/category/get-page
   * @secure
   */
  getPage = (
    query?: {
      /**
       * @format int32
       * @default 1
       */
      page?: number
      /**
       * @format int32
       * @default 10
       */
      size?: number
      keyword?: string
    },
    params: RequestParams = {}
  ) =>
    this.request<ResultOutputCategoryPage, any>({
      path: `/api/admin/category/get-page`,
      method: 'GET',
      query: query,
      secure: true,
      format: 'json',
      ...params,
    })
  /**
   * No description
   *
   * @tags category
   * @name Get
   * @request GET:/api/admin/category/get
   * @secure
   */
  get = (
    query?: {
      id?: string
    },
    params: RequestParams = {}
  ) =>
    this.request<ResultOutputCategoryRow, any>({
      path: `/api/admin/category/get`,
      method: 'GET',
      query: query,
      secure: true,
      format: 'json',
      ...params,
    })
  /**
   * No description
   *
   * @tags category
   * @name Add
   * @request POST:/api/admin/category/add
   * @secure
   */
  add = (data: CategoryEdit, params: RequestParams = {}) =>
    this.request<ResultOutputString, any>({
      path: `/api/admin/category/add`,
      method: 'POST',
      body: data,
      secure: true,
      type: ContentType.Json,
      format: 'json',
      ...params,
    })
  /**
   * No description
   *
   * @tags category
   * @name Update
   * @request POST:/api/admin/category/update
   * @secure
   */
  update = (
    data: CategoryEdit,
    query?: {
      id?: string
      /** @format int32 */
      revision?: number
    },
    params: RequestParams = {}
  ) =>
    this.request<ResultOutputString, any>({
      path: `/api/admin/category/update`,
      method: 'POST',
      query: query,
      body: data,
      secure: true,
      type: ContentType.Json,
      format: 'json',
      ...params,
    })
  /**
   * No description
   *
   * @tags category
   * @name Disable
   * @request POST:/api/admin/category/disable
   * @secure
   */
  disable = (
    query?: {
      id?: string
      /** @format int32 */
      revision?: number
    },
    params: RequestParams = {}
  ) =>
    this.request<ResultOutputString, any>({
      path: `/api/admin/category/disable`,
      method: 'POST',
      query: query,
      secure: true,
      format: 'json',
      ...params,
    })
}
