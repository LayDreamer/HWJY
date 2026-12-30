/** 结果输出 */
export interface ResultOutputReviewScope {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: ReviewScope;
}

export interface ReviewScope {
  subjectId?: string | null;
  orgId?: string | null;
  orgName?: string | null;
  actions?: string[] | null;
}

export interface ResponseStatusData {
  code?: string | null;
  msg?: string | null;
  success?: boolean;
  traceId?: string | null;
}

export interface ReviewFilter {
  expectedOrgId?: string | null;
  sourceInstance?: string | null;
  reason?: string | null;
  batchId?: string | null;
  /** @format int32 */
  page?: number;
  /** @format int32 */
  size?: number;
}

/** 结果输出 */
export interface ResultOutputReviewBoard {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: ReviewBoard;
}

export interface ReviewBoard {
  /** @format int32 */
  total?: number;
  /** @format int32 */
  comparable?: number;
  /** @format int32 */
  incomparable?: number;
  totals?: ReviewTotal[] | null;
  sources?: string[] | null;
  reasons?: string[] | null;
  batches?: string[] | null;
  items?: ReviewRow[] | null;
}

export interface ReviewTotal {
  productId?: string | null;
  standardQuantity?: string | null;
  standardUnit?: string | null;
  sourceInstance?: string | null;
}

export interface ReviewRow {
  id?: string | null;
  subjectId?: string | null;
  orgId?: string | null;
  sourceInstance?: string | null;
  company?: string | null;
  sourceKey?: string | null;
  productCode?: string | null;
  productName?: string | null;
  spec?: string | null;
  batchId?: string | null;
  occurredAt?: string | null;
  observedAt?: string | null;
  quantity?: string | null;
  unit?: string | null;
  documentType?: string | null;
  evidenceRef?: string | null;
  sourceVersion?: string | null;
  productKey?: string | null;
  originalLine?: string | null;
  productId?: string | null;
  mappingVersion?: string | null;
  unitRuleVersion?: string | null;
  standardQuantity?: string | null;
  standardUnit?: string | null;
  reason?: string | null;
  factor?: string | null;
  validFrom?: string | null;
  validUntil?: string | null;
  basis?: string | null;
  status?: string | null;
  /** @format int32 */
  version?: number;
  canSupplement?: boolean;
  proposalRef?: string | null;
  proposedFactor?: string | null;
  disposal?: boolean;
  ownProposal?: boolean;
  adoptionRef?: string | null;
  adoption?: string | null;
}

export interface ReviewKey {
  expectedOrgId?: string | null;
  id?: string | null;
}

/** 结果输出 */
export interface ResultOutputReviewDetail {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: ReviewDetail;
}

export interface ReviewDetail {
  row?: ReviewRow;
  history?: ReviewEvent[] | null;
}

export interface ReviewEvent {
  /** @format int32 */
  version?: number;
  action?: string | null;
  at?: string | null;
  evidenceRef?: string | null;
  decision?: string | null;
  before?: ReviewRow;
  after?: ReviewRow;
}

export interface ReviewLookup {
  subjectId?: string | null;
  orgId?: string | null;
  sourceInstance?: string | null;
  sourceKey?: string | null;
  productCode?: string | null;
  batchId?: string | null;
  occurredAt?: string | null;
  quantity?: string | null;
  unit?: string | null;
  /** @format int32 */
  version?: number | null;
}

/** 结果输出 */
export interface ResultOutputReviewRow {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: ReviewRow;
}

export interface ReviewImport {
  expectedOrgId?: string | null;
}

/** 结果输出 */
export interface ResultOutputReviewReceipt {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: ReviewReceipt;
}

export interface ReviewReceipt {
  /** @format int32 */
  affected?: number;
  /** @format int32 */
  version?: number;
  status?: string | null;
}

export interface ReviewCommand {
  expectedOrgId?: string | null;
  id?: string | null;
  /** @format int32 */
  expectedVersion?: number;
  evidenceRef?: string | null;
  factor?: string | null;
  decision?: string | null;
}
