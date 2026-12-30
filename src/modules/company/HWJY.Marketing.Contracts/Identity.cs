namespace HWJY.Marketing.Contracts;

/// <summary>脱敏包装节点。实物标识可由盖、瓶共用，不是包装根或活动权益键。</summary>
public sealed record TraceNode(string CodeId, string PhysicalItemId, string CodeType, string EvidenceRef);

/// <summary>UTC 左闭右开；仅 Active 边在当前图的 At 时点生效。</summary>
public sealed record TraceEdge(string ParentCodeId, string ChildCodeId, string RelationType,
    string ValidFrom, string ValidUntil, string EvidenceRef, string Status);

public sealed record TraceGraph(string At, string RelationVersion, string RootCodeId, string Status,
    string Reason, TraceNode[] Nodes, TraceEdge[] Edges);

/// <summary>
/// 内部运营人员可见的识别快照，不包含原码，也不发放或计算权益。
/// 主字段按 OccurredAt 解析。历史或当前存在冲突时整体保留限制，两个图单列各自状态。
/// </summary>
public sealed record TraceResult(
    string CodeId, string PhysicalItemId, string RootCodeId, string ProductId, string BatchId,
    string RelationVersion, string ObservedAt, string Status, string Reason, string EvidenceRef,
    string SourceInstance, string SourceKey, string Domain, string CodeType, string ProductCode,
    string ProductName, string SourceVersion, string MappingVersion, string ActivityRef,
    string ActivityStatus, string OccurredAt, TraceGraph Historical, TraceGraph Current, string? ProbeId = null);
