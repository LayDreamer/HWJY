import type * as Dto from './data-contracts'

// OpenAPI marks all properties optional. The editor works on complete server snapshots
// with empty selections represented by an empty string, never an inferred policy.
type Complete<T> = T extends (infer Item)[] ? Complete<NonNullable<Item>>[] : T extends object ? { [K in keyof T]-?: Complete<NonNullable<T[K]>> } : T

export type Capability = Complete<Dto.Capability>
export type Group = Complete<Dto.DesignGroup>
export type Pool = Complete<Dto.DesignPool>
export type DesignConfig = Complete<Dto.DesignConfig>
export type TrialResult = Omit<Complete<Dto.TrialResult>, 'groups'> & {
  groups: (Complete<Dto.GroupResult> & { status: 'hit' | 'excluded' | 'pending' })[]
}
export type Kind = 'template' | 'plan' | 'campaign'
export type Status = 'draft' | 'pending' | 'approved'
export type Scope = Complete<Dto.DesignScope>
export type Version = Complete<Dto.DesignReceipt>
type Snapshot = Complete<Dto.DesignRow> & { kind: Kind; status: Status }
type Invitation = Complete<Dto.DesignInvitation> & { kind: Kind; status: Status }
export type Row = Snapshot | (Invitation & Partial<Snapshot>)
export type Detail = Omit<Complete<Dto.DesignDetails>, 'history'> & Snapshot & { history: Snapshot[] }
export type Preview = Omit<Complete<Dto.PreviewPage>, 'until' | 'trial'> & { trial: Pick<TrialResult, 'valid' | 'issues' | 'groups'>; until: string | null }
export type Edit = {
  action: 'create' | 'save' | 'copy' | 'revise' | 'enable' | 'disable' | 'submit' | 'withdraw'
  id?: string
  revision?: number
  kind?: Kind
  name?: string
  config?: DesignConfig
}
export type Review = Version & { action: 'approve' | 'reject' }
export type Authorize = Version & { action: 'grant' | 'revoke'; userId: string; until: string }
export type Api = {
  scope: [undefined, Scope]
  list: [{ kind: Kind; keyword: string; page: number; size: number; status?: Status }, { items: Row[]; total: number }]
  detail: [{ id: string; revision?: number }, Detail]
  trial: [{ id?: string; revision?: number; config: DesignConfig }, TrialResult]
  edit: [Edit, Version]
  review: [Review, Version]
  authorize: [Authorize, Version]
  preview: [Version & { sample?: string }, Preview]
  inbox: [Record<string, never>, Invitation[]]
}
