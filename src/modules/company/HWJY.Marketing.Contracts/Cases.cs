namespace HWJY.Marketing.Contracts;

/// <summary>开单使用服务端识别凭据。其他操作必须携带原工单及其版本。</summary>
public sealed record CaseCommand(string ExpectedOrgId, string Action, string CaseId = "",
    string? ProbeId = null, string? ExpectedVersion = null, string? EvidenceRef = null, string? Decision = null);

public sealed record CaseFilter(string ExpectedOrgId, string? State = null, string? CodeId = null,
    string? CaseId = null, int Page = 1, int Size = 20);

public sealed record CasePage(int Total, List<CaseRow> Items);

/// <summary>Actions 仅表示当前用户符合工单状态和分岗要求的操作，实际办理仍须校验功能权限。</summary>
public sealed record CaseRow(string CaseId, string Version, string CodeId, string PhysicalItemId, string SourceInstance,
    string OriginalStatus, string Reason, string OccurredAt, string State, string Decision, string Conclusion,
    string MappingStatus, string RecheckStatus, string CorrectionStatus, string AppealId, string UpdatedAt, string[] Actions);

/// <summary>保留动作发生时的结论、映射和生效时刻，ActorLabel 仅在本单内区分人员。</summary>
public sealed record CaseEntry(string Version, string Action, string ActorLabel, string At, string EvidenceRef,
    string Decision, string Conclusion, string State, string AppealId, string MappingVersion, string ProductId,
    string RelationVersion, string MappingStatus, string RecheckStatus, string CorrectionStatus, string ReceiptId);

public sealed record CaseDetail(CaseRow Row, List<CaseEntry> Entries, string ReceiptId);
