/** 结果输出 */
export interface ResultOutputListDataset {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  /** 数据 */
  data?: Dataset[] | null;
}

export interface Dataset {
  source?: string | null;
  company?: string | null;
  instance?: string | null;
  group?: string | null;
  round?: string | null;
  targetPrefix?: string | null;
  family?: string | null;
}

export interface TaskCommand {
  source?: string | null;
  action?: string | null;
  id?: string | null;
  /** @format int32 */
  seconds?: number;
  range?: Selection;
}

export interface Selection {
  table?: string | null;
  first?: string | null;
  last?: string | null;
}

/** 结果输出 */
export interface ResultOutputString {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  /** 数据 */
  data?: string | null;
}

export interface ScopeFilter {
  source?: string | null;
  table?: string | null;
  round?: string | null;
  keyword?: string | null;
  /** @format int32 */
  page?: number;
  /** @format int32 */
  size?: number;
  field?: string | null;
  exceptions?: boolean;
  historical?: boolean;
}

/** 结果输出 */
export interface ResultOutputCenter {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: Center;
}

export interface Center {
  instance?: string | null;
  company?: string | null;
  setting?: ScopeSetting;
  objects?: ObjectInfo[] | null;
  tasks?: PageTaskState;
  runs?: PageRunInfo;
  mappings?: PageLinkInfo;
  /** @format int32 */
  pending?: number;
  /** @format int32 */
  backlog?: number;
  /** @format int32 */
  failures?: number;
  /** @format int32 */
  governed?: number;
  /** @format int32 */
  issues?: number;
  pulse?: string | null;
  policy?: PolicyInfo;
  collector?: string | null;
  leaseUntil?: string | null;
  nextDue?: string | null;
  agentHeartbeat?: string | null;
  agentState?: string | null;
  preflight?: string | null;
  checkedAt?: string | null;
  lastActivity?: string | null;
}

export interface ScopeSetting {
  source?: string | null;
  /** @format int32 */
  version?: number;
  enabled?: boolean;
  /** @format int32 */
  page?: number;
  /** @format int32 */
  timeout?: number;
  /** @format int32 */
  retries?: number;
  policy?: PolicyEdit;
}

export interface PolicyEdit {
  /** @format int32 */
  revision?: number;
  enabled?: boolean;
  basis?: string | null;
  table?: string | null;
  key?: string | null;
  allow?: boolean;
}

export interface ObjectInfo {
  table?: string | null;
  scope?: string | null;
  fields?: string | null;
  schema?: string | null;
  /** @format int32 */
  rows?: number;
  /** @format int32 */
  staged?: number;
  /** @format int32 */
  changed?: number;
  round?: string | null;
  published?: string | null;
}

export interface PageTaskState {
  /** @format int32 */
  total?: number;
  items?: TaskState[] | null;
}

export interface TaskState {
  id?: string | null;
  action?: string | null;
  state?: string | null;
  round?: string | null;
  /** @format int32 */
  period?: number;
  /** @format int32 */
  cycle?: number;
  heartbeat?: string | null;
  error?: string | null;
  due?: string | null;
}

export interface PageRunInfo {
  /** @format int32 */
  total?: number;
  items?: RunInfo[] | null;
}

export interface RunInfo {
  id?: string | null;
  round?: string | null;
  instance?: string | null;
  scope?: string | null;
  table?: string | null;
  schedule?: string | null;
  state?: string | null;
  /** @format int32 */
  attempt?: number;
  started?: string | null;
  ended?: string | null;
  /** @format int32 */
  rows?: number;
  /** @format int32 */
  staged?: number;
  /** @format int32 */
  published?: number;
  /** @format int32 */
  added?: number;
  /** @format int32 */
  changed?: number;
  /** @format int32 */
  absent?: number;
  /** @format int32 */
  batches?: number;
  governance?: string | null;
  failure?: string | null;
  sequence?: string | null;
  baseline?: string | null;
  previous?: string | null;
  checkpoint?: string | null;
  digest?: string | null;
  /** @format int32 */
  profileVersion?: number;
  schema?: string | null;
  publishedAt?: string | null;
  /** @format double */
  seconds?: number | null;
  recentBatches?: BatchInfo[] | null;
}

export interface BatchInfo {
  /** @format int32 */
  attempt?: number;
  /** @format int32 */
  sequence?: number;
  /** @format int32 */
  rows?: number;
  digest?: string | null;
  state?: string | null;
  at?: string | null;
}

export interface PageLinkInfo {
  /** @format int32 */
  total?: number;
  items?: LinkInfo[] | null;
}

export interface LinkInfo {
  id?: string | null;
  objectName?: string | null;
  row?: string | null;
  target?: string | null;
  basis?: string | null;
  start?: string | null;
  end?: string | null;
  creator?: string | null;
  reviewer?: string | null;
  round?: string | null;
  disposition?: string | null;
  effective?: string | null;
}

export interface PolicyInfo {
  /** @format int32 */
  revision?: number;
  enabled?: boolean;
  duty?: string | null;
  /** @format int32 */
  exportLimit?: number;
  roster?: string[] | null;
  audit?: string[] | null;
  plans?: string[] | null;
}

/** 结果输出 */
export interface ResultOutputEvidencePage {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: EvidencePage;
}

export interface EvidencePage {
  round?: string | null;
  /** @format int32 */
  total?: number;
  items?: Fact[] | null;
  summary?: string | null;
  stamp?: string | null;
}

export interface Fact {
  id?: string | null;
  observation?: string | null;
  fields?: string | null;
  note?: string | null;
  mapping?: string | null;
  issue?: string | null;
  state?: string | null;
  seen?: string | null;
  change?: string | null;
  rebuilt?: string | null;
  effective?: string | null;
  rebuiltTarget?: string | null;
}

export interface MapCommand {
  source?: string | null;
  table?: string | null;
  id?: string | null;
  basis?: string | null;
  target?: string | null;
  round?: string | null;
  application?: string | null;
  decision?: string | null;
}

export interface AuditInput {
  id?: string | null;
  action?: string | null;
  evidence?: string | null;
}

/** 结果输出 */
export interface ResultOutputPageRunInfo {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: PageRunInfo;
}

/** 结果输出 */
export interface ResultOutputRunDetails {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: RunDetails;
}

export interface RunDetails {
  run?: RunInfo;
  batches?: BatchInfo[] | null;
  inputs?: Record<string, string> | null;
  /** @format int32 */
  issueCount?: number;
}

/** 结果输出 */
export interface ResultOutputPageProductRow {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: PageProductRow;
}

export interface PageProductRow {
  /** @format int32 */
  total?: number;
  items?: ProductRow[] | null;
}

export interface ProductRow {
  source?: string | null;
  instance?: string | null;
  objectId?: string | null;
  sourceId?: string | null;
  sourceKey?: string | null;
  version?: string | null;
  origin?: string | null;
  observation?: string | null;
  company?: string | null;
  code?: string | null;
  name?: string | null;
  category?: string | null;
  spec?: string | null;
  packLevel?: string | null;
  rate?: string | null;
  pure?: string | null;
  deleted?: string | null;
  checked?: string | null;
  updated?: string | null;
  observed?: string | null;
  unifiedId?: string | null;
  warnings?: string[] | null;
  missingFields?: string[] | null;
}

/** 结果输出 */
export interface ResultOutputProductDetails {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: ProductDetails;
}

export interface ProductDetails {
  product?: ProductRow;
  history?: MappingRow[] | null;
  issues?: Issue[] | null;
}

export interface MappingRow {
  source?: string | null;
  sourceKey?: string | null;
  unifiedId?: string | null;
  revision?: string | null;
  from?: string | null;
  until?: string | null;
  approvedBy?: string | null;
  basis?: string | null;
  version?: string | null;
  observation?: string | null;
}

export interface Issue {
  id?: string | null;
  source?: string | null;
  objectId?: string | null;
  sourceKey?: string | null;
  reason?: string | null;
  details?: string | null;
  state?: string | null;
  version?: string | null;
  observation?: string | null;
  origin?: string | null;
  handler?: string | null;
  reviewer?: string | null;
  evidence?: string | null;
  reviewEvidence?: string | null;
}

/** 结果输出 */
export interface ResultOutputPageUnifiedRow {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: PageUnifiedRow;
}

export interface PageUnifiedRow {
  /** @format int32 */
  total?: number;
  items?: UnifiedRow[] | null;
}

export interface UnifiedRow {
  id?: string | null;
  code?: string | null;
  name?: string | null;
  category?: string | null;
  unit?: string | null;
  status?: string | null;
  /** @format int32 */
  sources?: number;
  revision?: string | null;
}

/** 结果输出 */
export interface ResultOutputUnifiedDetails {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: UnifiedDetails;
}

export interface UnifiedDetails {
  product?: UnifiedRow;
  sources?: ProductRow[] | null;
  history?: MappingRow[] | null;
  outbound?: Outbound[] | null;
  /** @format int32 */
  outboundTotal?: number;
  totals?: TraceSummary;
}

export interface Outbound {
  company?: string | null;
  companyName?: string | null;
  product?: string | null;
  productName?: string | null;
  productTime?: string | null;
  task?: string | null;
  packed?: string | null;
  sheet?: string | null;
  status?: string | null;
  created?: string | null;
  outAt?: string | null;
  line?: string | null;
  lineTime?: string | null;
  /** @format int32 */
  quantity?: number;
  box?: string | null;
  boxAlias?: string | null;
  activity?: string | null;
  link?: string | null;
  units?: UnitTrace[] | null;
  unifiedId?: string | null;
  round?: string | null;
  inputs?: Record<string, string> | null;
  alerts?: string[] | null;
}

export interface UnitTrace {
  id?: string | null;
  position?: string | null;
  boxId?: string | null;
  codeAlias?: string | null;
  slot?: string | null;
  /** @format int32 */
  codeCount?: number;
  /** @format int32 */
  slotCount?: number;
  scans?: Scan[] | null;
  winners?: Candidate[] | null;
}

export interface Scan {
  id?: string | null;
  activity?: string | null;
  product?: string | null;
  time?: string | null;
  win?: string | null;
  observation?: string | null;
}

export interface Candidate {
  id?: string | null;
  prizeType?: string | null;
  time?: string | null;
  status?: string | null;
  deleted?: string | null;
  eligible?: boolean;
  observation?: string | null;
}

export interface TraceSummary {
  /** @format int32 */
  companies?: number;
  /** @format int32 */
  heads?: number;
  /** @format int32 */
  lines?: number;
  /** @format int32 */
  links?: number;
  /** @format int32 */
  quantity?: number;
  /** @format int32 */
  boxes?: number;
  /** @format int32 */
  units?: number;
  /** @format int32 */
  slots?: number;
  /** @format int32 */
  scans?: number;
  /** @format int32 */
  candidates?: number;
  /** @format int32 */
  both?: number;
}

export interface TraceFilter {
  activity?: string | null;
  product?: string | null;
  sheet?: string | null;
  code?: string | null;
  round?: string | null;
  /** @format int32 */
  page?: number;
  /** @format int32 */
  size?: number;
}

/** 结果输出 */
export interface ResultOutputTracePage {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: TracePage;
}

export interface TracePage {
  /** @format int32 */
  total?: number;
  items?: Outbound[] | null;
  summary?: TraceSummary;
  alerts?: string[] | null;
}

/** 结果输出 */
export interface ResultOutputPageIssue {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: PageIssue;
}

export interface PageIssue {
  /** @format int32 */
  total?: number;
  items?: Issue[] | null;
}

/** 结果输出 */
export interface ResultOutputIssue {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: Issue;
}

/** 结果输出 */
export interface ResultOutputListFieldValue {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  /** 数据 */
  data?: FieldValue[] | null;
}

export interface FieldValue {
  name?: string | null;
  type?: string | null;
  value?: string | null;
  state?: string | null;
}

export interface ChangeInput {
  expectedRevision?: string | null;
  action?: string | null;
  productKey?: string | null;
  activityKey?: string | null;
  code?: string | null;
  name?: string | null;
  basis?: string | null;
}

/** 结果输出 */
export interface ResultOutputRevision {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: Revision;
}

export interface Revision {
  version?: string | null;
  productId?: string | null;
  recoveryPending?: boolean;
}

export interface RebuildInput {
  source?: string | null;
  table?: string | null;
  round?: string | null;
  mapping?: string | null;
  first?: string | null;
  last?: string | null;
  preview?: string | null;
}

/** 结果输出 */
export interface ResultOutputPreviewResult {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: PreviewResult;
}

export interface PreviewResult {
  mapping?: string | null;
  digest?: string | null;
  /** @format int32 */
  added?: number;
  /** @format int32 */
  changed?: number;
  /** @format int32 */
  retired?: number;
  /** @format int32 */
  same?: number;
  differences?: string[] | null;
}

export interface PathInput {
  source?: string | null;
  table?: string | null;
  key?: string | null;
  versions?: Record<string, string> | null;
  /** @format int32 */
  page?: number;
  /** @format int32 */
  size?: number;
}

/** 结果输出 */
export interface ResultOutputPathResult {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: PathResult;
}

export interface PathResult {
  versions?: Record<string, string> | null;
  /** @format int32 */
  total?: number;
  items?: EvidenceNode[] | null;
}

export interface EvidenceNode {
  instance?: string | null;
  company?: string | null;
  table?: string | null;
  id?: string | null;
  round?: string | null;
  published?: string | null;
  seen?: string | null;
  mapping?: string | null;
  basis?: string | null;
  confidence?: string | null;
}
