/** 结果输出 */
export interface ResultOutputScopeView {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: ScopeView;
}

export interface ScopeView {
  orgId?: string | null;
  subjectId?: string | null;
  duty?: string | null;
  actions?: string[] | null;
}

export interface ResponseStatusData {
  code?: string | null;
  msg?: string | null;
  success?: boolean;
  traceId?: string | null;
}

export interface StockPageInput {
  expectedOrgId?: string | null;
  /** @format int32 */
  page?: number;
  /** @format int32 */
  size?: number;
  status?: string | null;
  keyword?: string | null;
}

/** 结果输出 */
export interface ResultOutputPageView {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: PageView;
}

export interface PageView {
  /** @format int32 */
  total?: number;
  items?: TaskView[] | null;
  coverage?: Record<string, number> | null;
}

export interface TaskView {
  id?: string | null;
  /** @format int32 */
  version?: number;
  status?: string | null;
  responsibility?: string | null;
  plan?: Plan;
  snapshot?: Snapshot;
  count?: CountResult;
  /** @format int32 */
  approved?: number | null;
  /** @format int32 */
  approvedVersion?: number | null;
  comparison?: Reconciliation;
  coverage?: string | null;
  actions?: string[] | null;
}

export interface Plan {
  dealer?: string;
  shop?: string;
  cycle?: string | null;
  category?: string | null;
  period?: string | null;
  scopeVersion?: string | null;
  warehouse?: string | null;
  bin?: string | null;
  productCode?: string | null;
  batchId?: string | null;
  cutoff?: string | null;
  evidenceRef?: string | null;
}

export interface Snapshot {
  ledger?: string | null;
  authority?: string | null;
  sourceVersion?: string | null;
  evidenceRef?: string | null;
  productId?: string | null;
  mappingVersion?: string | null;
  unitRuleVersion?: string | null;
  standardUnit?: string | null;
  /** @format int32 */
  book?: number | null;
  /** @format int32 */
  nanda?: number | null;
  /** @format int32 */
  etsCodes?: number | null;
  /** @format int32 */
  etsComparable?: number | null;
  /** @format int32 */
  received?: number;
  /** @format int32 */
  shipped?: number;
  rightsCleared?: boolean;
  ownershipClear?: boolean;
  alerts?: string[] | null;
  sourceInstance?: string | null;
  sourceKey?: string | null;
  scopeKey?: string | null;
  validFrom?: string | null;
  validUntil?: string | null;
  relationVersion?: string | null;
  sourceStatus?: string | null;
}

export interface CountResult {
  /** @format int32 */
  total?: number;
  /** @format int32 */
  coded?: number;
  /** @format int32 */
  batch?: number;
  /** @format int32 */
  uncoded?: number;
  /** @format int32 */
  difference?: number | null;
  physicalIds?: string[] | null;
  alerts?: string[] | null;
  isCorrection?: boolean;
}

export interface Reconciliation {
  /** @format int32 */
  afterCutoff?: number | null;
  /** @format int32 */
  nandaGap?: number | null;
  /** @format int32 */
  etsGap?: number | null;
  eligible?: boolean;
  errors?: string[] | null;
}

export interface DetailInput {
  expectedOrgId?: string | null;
  id?: string | null;
}

/** 结果输出 */
export interface ResultOutputDetailView {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: DetailView;
}

export interface DetailView {
  task?: TaskView;
  history?: HistoryView[] | null;
}

export interface HistoryView {
  /** @format int32 */
  version?: number;
  action?: string | null;
  duty?: string | null;
  at?: string | null;
  status?: string | null;
  reason?: string | null;
  evidenceRef?: string | null;
  photoRef?: string | null;
  lines?: CountLine[] | null;
  count?: CountResult;
  batchKey?: string | null;
  check?: Reconciliation;
}

export interface CountLine {
  mode?: string | null;
  /** @format int32 */
  quantity: number;
  unit?: string | null;
  code?: string | null;
}

export interface CreateInput {
  expectedOrgId?: string | null;
  plan?: Plan;
}

/** 结果输出 */
export interface ResultOutputReceipt {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: Receipt;
}

export interface Receipt {
  id?: string | null;
  /** @format int32 */
  version?: number;
  status?: string | null;
  batchKey?: string | null;
}

export interface ReportInput {
  expectedOrgId?: string | null;
  id?: string | null;
  /** @format int32 */
  version?: number;
  lines?: CountLine[] | null;
  evidenceRef?: string | null;
  reason?: string | null;
  photoRef?: string | null;
  relabel?: boolean;
}

export interface ReviewInput {
  expectedOrgId?: string | null;
  id?: string | null;
  /** @format int32 */
  version?: number;
  decision?: string | null;
  reason?: string | null;
  evidenceRef?: string | null;
}

export interface CheckInput {
  expectedOrgId?: string | null;
  id?: string | null;
  /** @format int32 */
  version?: number;
}
