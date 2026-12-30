/** 结果输出 */
export interface ResultOutputDesignScope {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: DesignScope;
}

export interface DesignScope {
  orgId?: string | null;
  userId?: string | null;
  permissions?: string[] | null;
  recipients?: DesignRecipient[] | null;
  capabilities?: Capability[] | null;
  samples?: string[] | null;
  examples?: Record<string, DesignConfig> | null;
}

export interface DesignRecipient {
  id?: string | null;
  label?: string | null;
}

export interface Capability {
  key?: string | null;
  label?: string | null;
  enabled?: boolean;
  reason?: string | null;
}

export interface DesignConfig {
  components?: string[] | null;
  start?: string | null;
  end?: string | null;
  identity?: string | null;
  channel?: string | null;
  period?: string | null;
  /** @format int32 */
  participationLimit?: number;
  /** @format int32 */
  winLimit?: number;
  /** @format int32 */
  claimLimit?: number;
  claimStart?: string | null;
  claimEnd?: string | null;
  redeemStart?: string | null;
  redeemEnd?: string | null;
  redeemStore?: string | null;
  allowReuse?: boolean;
  material?: string | null;
  materialUntil?: string | null;
  groups?: DesignGroup[] | null;
  pools?: DesignPool[] | null;
  /** @format int32 */
  targetCount?: number;
  /** @format int32 */
  unitCents?: number;
  /** @format int32 */
  channelCents?: number;
  /** @format int32 */
  feeBps?: number;
  /** @format int32 */
  requestedCents?: number;
  /** @format int32 */
  availableCents?: number;
  account?: string | null;
  merchant?: string | null;
  payer?: string | null;
  authorization?: string | null;
}

export interface DesignGroup {
  product?: string | null;
  batch?: string | null;
  region?: string | null;
  roster?: string | null;
  requireSale?: boolean;
  /** @format int32 */
  priority?: number;
  pool?: string | null;
  stack?: boolean;
  stackApproval?: string | null;
}

export interface DesignPool {
  key?: string | null;
  mode?: string | null;
  /** @format int32 */
  rounds?: number;
  /** @format int32 */
  slots?: number;
  /** @format int32 */
  missCount?: number;
  /** @format int32 */
  missValue?: number;
  /** @format int32 */
  sealedSlots?: number;
  continueOnExhaust?: boolean;
  prizes?: DesignPrize[] | null;
}

export interface DesignPrize {
  kind?: string | null;
  /** @format int32 */
  count?: number;
  /** @format int32 */
  priceCents?: number;
  /** @format int32 */
  value?: number;
}

export interface ResponseStatusData {
  code?: string | null;
  msg?: string | null;
  success?: boolean;
  traceId?: string | null;
}

export interface DesignSearch {
  expectedOrgId?: string | null;
  kind?: string | null;
  keyword?: string | null;
  /** @format int32 */
  page?: number;
  /** @format int32 */
  size?: number;
  status?: string | null;
}

/** 结果输出 */
export interface ResultOutputDesignPage {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: DesignPage;
}

export interface DesignPage {
  items?: DesignRow[] | null;
  /** @format int32 */
  total?: number;
}

export interface DesignRow {
  id?: string | null;
  kind?: string | null;
  name?: string | null;
  status?: string | null;
  enabled?: boolean;
  /** @format int32 */
  revision?: number;
  templateId?: string | null;
  /** @format int32 */
  templateVersion?: number;
  ownerId?: string | null;
  /** @format int32 */
  used?: number;
  updatedAt?: string | null;
  operation?: string | null;
  /** @format int32 */
  basisRevision?: number;
  ruleVersion?: string | null;
  sourceId?: string | null;
  /** @format int32 */
  sourceRevision?: number;
}

export interface DesignQuery {
  expectedOrgId?: string | null;
  id?: string | null;
  /** @format int32 */
  revision?: number | null;
}

/** 结果输出 */
export interface ResultOutputDesignDetails {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: DesignDetails;
}

export interface DesignDetails {
  id?: string | null;
  kind?: string | null;
  name?: string | null;
  status?: string | null;
  enabled?: boolean;
  /** @format int32 */
  revision?: number;
  templateId?: string | null;
  /** @format int32 */
  templateVersion?: number;
  ownerId?: string | null;
  /** @format int32 */
  used?: number;
  updatedAt?: string | null;
  operation?: string | null;
  /** @format int32 */
  basisRevision?: number;
  ruleVersion?: string | null;
  sourceId?: string | null;
  /** @format int32 */
  sourceRevision?: number;
  config?: DesignConfig;
  history?: DesignRow[] | null;
  grants?: DesignGrant[] | null;
}

export interface DesignGrant {
  userId?: string | null;
  until?: string | null;
}

export interface DesignTrial {
  expectedOrgId?: string | null;
  config?: DesignConfig;
  id?: string | null;
  /** @format int32 */
  revision?: number | null;
}

/** 结果输出 */
export interface ResultOutputTrialResult {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: TrialResult;
}

export interface TrialResult {
  valid?: boolean;
  issues?: DesignIssue[] | null;
  budget?: BudgetResult;
  groups?: GroupResult[] | null;
}

export interface DesignIssue {
  field?: string | null;
  code?: string | null;
  reason?: string | null;
}

export interface BudgetResult {
  /** @format int32 */
  targetCount?: number;
  /** @format int32 */
  theoreticalCount?: number;
  /** @format int32 */
  currentCount?: number;
  /** @format int32 */
  guaranteedCount?: number;
  /** @format int32 */
  prizeCents?: number;
  /** @format int32 */
  channelCents?: number;
  /** @format int32 */
  totalCents?: number;
  /** @format int32 */
  expectedCents?: number;
  /** @format int32 */
  policyCents?: number;
  /** @format int32 */
  requestedCents?: number;
  /** @format int32 */
  availableCents?: number;
  /** @format int32 */
  gapCents?: number;
  /** @format int32 */
  remainingCents?: number;
  /** @format int32 */
  policyGapCents?: number;
  /** @format int32 */
  allocationGapCents?: number;
  /** @format int32 */
  missCount?: number;
  /** @format int32 */
  used?: number;
  /** @format int32 */
  poolSlots?: number;
  /** @format int32 */
  prizeSlots?: number;
  /** @format int32 */
  distinctItems?: number | null;
}

export interface GroupResult {
  /** @format int32 */
  index?: number;
  status?: string | null;
  reason?: string | null;
  evidenceRef?: string | null;
}

export interface DesignEdit {
  expectedOrgId?: string | null;
  action?: string | null;
  id?: string | null;
  /** @format int32 */
  revision?: number | null;
  kind?: string | null;
  name?: string | null;
  config?: DesignConfig;
}

/** 结果输出 */
export interface ResultOutputDesignReceipt {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: DesignReceipt;
}

export interface DesignReceipt {
  id?: string | null;
  /** @format int32 */
  revision?: number;
}

export interface DesignReview {
  expectedOrgId?: string | null;
  action?: string | null;
  id?: string | null;
  /** @format int32 */
  revision?: number;
}

export interface DesignAuthorization {
  expectedOrgId?: string | null;
  action?: string | null;
  id?: string | null;
  /** @format int32 */
  revision?: number;
  userId?: string | null;
  until?: string | null;
}

export interface DesignInbox {
  expectedOrgId?: string | null;
}

/** 结果输出 */
export interface ResultOutputDesignInvitationArray {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  /** 数据 */
  data?: DesignInvitation[] | null;
}

export interface DesignInvitation {
  id?: string | null;
  name?: string | null;
  kind?: string | null;
  status?: string | null;
  enabled?: boolean;
  /** @format int32 */
  revision?: number;
  until?: string | null;
}

export interface DesignPreview {
  expectedOrgId?: string | null;
  id?: string | null;
  /** @format int32 */
  revision?: number;
  sample?: string | null;
}

/** 结果输出 */
export interface ResultOutputPreviewPage {
  /** 是否成功标记 */
  success?: boolean;
  /** 编码 */
  code?: string | null;
  /** 消息 */
  msg?: string | null;
  /** Request trace identifier, populated for P0 error responses. */
  traceId?: string | null;
  data?: PreviewPage;
}

export interface PreviewPage {
  id?: string | null;
  name?: string | null;
  /** @format int32 */
  revision?: number;
  config?: PreviewRules;
  trial?: PreviewTrial;
  author?: string | null;
  until?: string | null;
}

export interface PreviewRules {
  material?: string | null;
  start?: string | null;
  end?: string | null;
  identity?: string | null;
  period?: string | null;
  /** @format int32 */
  participationLimit?: number;
  /** @format int32 */
  winLimit?: number;
  /** @format int32 */
  claimLimit?: number;
  claimStart?: string | null;
  claimEnd?: string | null;
  redeemStart?: string | null;
  redeemEnd?: string | null;
  redeemStore?: string | null;
  pools?: PreviewPool[] | null;
  groups?: PreviewTarget[] | null;
}

export interface PreviewPool {
  key?: string | null;
  /** @format int32 */
  rounds?: number;
  prizes?: PreviewPrize[] | null;
}

export interface PreviewPrize {
  kind?: string | null;
  /** @format int32 */
  count?: number;
  /** @format int32 */
  priceCents?: number;
}

export interface PreviewTarget {
  product?: string | null;
  batch?: string | null;
  roster?: string | null;
  requireSale?: boolean;
}

export interface PreviewTrial {
  valid?: boolean;
  issues?: DesignIssue[] | null;
  groups?: GroupResult[] | null;
}
