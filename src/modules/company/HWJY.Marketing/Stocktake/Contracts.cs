namespace HWJY.Marketing.Stocktake;

// Isolated v1. Stable references, quantities in base units unless a line carries its own unit.
public record Plan(string Cycle, string Category, string Period, string ScopeVersion, string Warehouse, string Bin,
    string ProductCode, string BatchId, string Cutoff, string EvidenceRef)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Dealer {get; init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Shop {get; init;}
}
public record CreateInput(string ExpectedOrgId, Plan Plan);
public record CountLine(string Mode, [property: System.Text.Json.Serialization.JsonRequired] int Quantity, string Unit, string? Code = null);
public record ReportInput(string ExpectedOrgId, string Id, int Version, CountLine[] Lines, string EvidenceRef,
    string Reason, string? PhotoRef = null, bool Relabel = false);
public record ReviewInput(string ExpectedOrgId, string Id, int Version, string Decision, string Reason, string EvidenceRef);
public record CheckInput(string ExpectedOrgId, string Id, int Version);
public record DetailInput(string ExpectedOrgId, string Id);
public record StockPageInput(string ExpectedOrgId, int Page = 1, int Size = 20, string? Status = null, string? Keyword = null);
public record Snapshot(string Ledger, string Authority, string SourceVersion, string EvidenceRef, string ProductId,
    string MappingVersion, string UnitRuleVersion, string StandardUnit, int? Book, int? Nanda, int? EtsCodes,
    int? EtsComparable, int Received, int Shipped, bool RightsCleared, bool OwnershipClear, string[] Alerts,
    string SourceInstance, string SourceKey, string ScopeKey, string ValidFrom, string ValidUntil, string RelationVersion, string SourceStatus);
public record CountResult(int Total, int Coded, int Batch, int Uncoded, int? Difference, string[] PhysicalIds,
    string[] Alerts)
{
    // Persist the fact that this is a correction, even when a returned count matches the book.
    public bool IsCorrection { get; init; }
}
public record Reconciliation(int? AfterCutoff, int? NandaGap, int? EtsGap, bool Eligible, string[] Errors);
public record ScopeView(string OrgId, string SubjectId, string Duty, string[] Actions);
public record TaskView(string Id, int Version, string Status, string Responsibility, Plan Plan, Snapshot Snapshot,
    CountResult? Count, int? Approved, int? ApprovedVersion, Reconciliation Comparison, string Coverage, string[] Actions);
public record HistoryView(int Version, string Action, string Duty, string At, string Status, string Reason,
    string EvidenceRef, string? PhotoRef, CountLine[]? Lines, CountResult? Count, string? BatchKey, Reconciliation? Check);
public record DetailView(TaskView Task, HistoryView[] History);
public record PageView(int Total, TaskView[] Items, Dictionary<string,int> Coverage);
public record Receipt(string Id, int Version, string Status, string? BatchKey);
public sealed class StockFault(string code, string field, string message) : Exception(message)
{
    public string Code { get; } = code;
    public string Field { get; } = field;
}
