/** 结果输出 */
export interface ResultOutputTraceScope {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: TraceScope;
}

export interface TraceScope {
  orgId?: string | null;
  subjectId?: string | null;
  actions?: string[] | null;
}

export interface ResponseStatusData {
  code?: string | null;
  msg?: string | null;
  success?: boolean;
  traceId?: string | null;
}

export interface TraceInput {
  expectedOrgId?: string | null;
  rawCode?: string | null;
  occurredAt?: string | null;
}

/** 结果输出 */
export interface ResultOutputTraceResult {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: TraceResult;
}

export interface TraceResult {
  codeId?: string | null;
  physicalItemId?: string | null;
  rootCodeId?: string | null;
  productId?: string | null;
  batchId?: string | null;
  relationVersion?: string | null;
  observedAt?: string | null;
  status?: string | null;
  reason?: string | null;
  evidenceRef?: string | null;
  sourceInstance?: string | null;
  sourceKey?: string | null;
  domain?: string | null;
  codeType?: string | null;
  productCode?: string | null;
  productName?: string | null;
  sourceVersion?: string | null;
  mappingVersion?: string | null;
  activityRef?: string | null;
  activityStatus?: string | null;
  occurredAt?: string | null;
  historical?: TraceGraph;
  current?: TraceGraph;
  probeId?: string | null;
}

export interface TraceGraph {
  at?: string | null;
  relationVersion?: string | null;
  rootCodeId?: string | null;
  status?: string | null;
  reason?: string | null;
  nodes?: TraceNode[] | null;
  edges?: TraceEdge[] | null;
}

export interface TraceNode {
  codeId?: string | null;
  physicalItemId?: string | null;
  codeType?: string | null;
  evidenceRef?: string | null;
}

export interface TraceEdge {
  parentCodeId?: string | null;
  childCodeId?: string | null;
  relationType?: string | null;
  validFrom?: string | null;
  validUntil?: string | null;
  evidenceRef?: string | null;
  status?: string | null;
}

export interface SceneInput {
  expectedOrgId?: string | null;
  rawCode?: string | null;
  occurredAt?: string | null;
  scene?: string | null;
}

/** 结果输出 */
export interface ResultOutputIdentification {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: Identification;
}

export interface Identification {
  codeId?: string | null;
  physicalItemId?: string | null;
  rootCodeId?: string | null;
  productId?: string | null;
  batchId?: string | null;
  relationVersion?: string | null;
  observedAt?: string | null;
  status?: string | null;
  reason?: string | null;
  evidenceRef?: string | null;
  sourceInstance?: string | null;
  occurredAt?: string | null;
  codeType?: string | null;
  mappingVersion?: string | null;
}

export interface CaseFilter {
  expectedOrgId?: string | null;
  state?: string | null;
  codeId?: string | null;
  caseId?: string | null;
  /** @format int32 */
  page?: number;
  /** @format int32 */
  size?: number;
}

/** 结果输出 */
export interface ResultOutputCasePage {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: CasePage;
}

export interface CasePage {
  /** @format int32 */
  total?: number;
  items?: CaseRow[] | null;
}

export interface CaseRow {
  caseId?: string | null;
  version?: string | null;
  codeId?: string | null;
  physicalItemId?: string | null;
  sourceInstance?: string | null;
  originalStatus?: string | null;
  reason?: string | null;
  occurredAt?: string | null;
  state?: string | null;
  decision?: string | null;
  conclusion?: string | null;
  mappingStatus?: string | null;
  recheckStatus?: string | null;
  correctionStatus?: string | null;
  appealId?: string | null;
  updatedAt?: string | null;
  actions?: string[] | null;
}

export interface DetailInput {
  expectedOrgId?: string | null;
  caseId?: string | null;
}

/** 结果输出 */
export interface ResultOutputCaseDetail {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: CaseDetail;
}

export interface CaseDetail {
  row?: CaseRow;
  entries?: CaseEntry[] | null;
  receiptId?: string | null;
}

export interface CaseEntry {
  version?: string | null;
  action?: string | null;
  actorLabel?: string | null;
  at?: string | null;
  evidenceRef?: string | null;
  decision?: string | null;
  conclusion?: string | null;
  state?: string | null;
  appealId?: string | null;
  mappingVersion?: string | null;
  productId?: string | null;
  relationVersion?: string | null;
  mappingStatus?: string | null;
  recheckStatus?: string | null;
  correctionStatus?: string | null;
  receiptId?: string | null;
}

export interface CaseCommand {
  expectedOrgId?: string | null;
  action?: string | null;
  caseId?: string | null;
  probeId?: string | null;
  expectedVersion?: string | null;
  evidenceRef?: string | null;
  decision?: string | null;
}
