namespace HWJY.Data.Contracts;

public record Page<T>(int Total, List<T> Items);
public record RunInfo(string Id, string Round, string Instance, string Scope, string Table, string Schedule, string State,
    int Attempt, string? Started, string? Ended, int Rows, int Staged, int Published, int Added, int Changed, int Absent,
    int Batches, string Governance, string? Failure, string? Sequence, string? Baseline, string? Previous, string? Checkpoint,
    string? Digest, int ProfileVersion, string Schema, string? PublishedAt, double? Seconds)
{
    public List<BatchInfo>? RecentBatches { get; init; }
}
public record BatchInfo(int Attempt, int Sequence, int Rows, string Digest, string State, string At);
public record RunDetails(RunInfo Run, List<BatchInfo> Batches, Dictionary<string, string> Inputs, int IssueCount);
public record FieldValue(string Name, string? Type, string? Value, string State);
public record ProductRow(string Source, string Instance, string ObjectId, string SourceId, string SourceKey, string Version,
    string Origin, string Observation, string Company, string? Code, string? Name, string? Category, string? Spec,
    string? PackLevel, string? Rate, string? Pure, string? Deleted, string? Checked, string? Updated, string Observed,
    string? UnifiedId, string[] Warnings, string[] MissingFields);
public record MappingRow(string Source, string SourceKey, string UnifiedId, string Revision, string From, string? Until,
    string ApprovedBy, string Basis, string Version, string Observation);
public record ProductDetails(ProductRow Product, List<MappingRow> History, List<Issue> Issues);
public record UnifiedRow(string Id, string Code, string Name, string Category, string Unit, string Status, int Sources, string Revision);
public record UnifiedDetails(UnifiedRow Product, List<ProductRow> Sources, List<MappingRow> History, List<Outbound> Outbound, int OutboundTotal, TraceSummary Totals);
public record Issue(string Id, string Source, string ObjectId, string? SourceKey, string Reason, string Details, string State,
    string Version, string? Observation, string? Origin, string? Handler, string? Reviewer, string? Evidence, string? ReviewEvidence);
public record AuditInput(string Id, string Action, string Evidence);
public record ChangeInput(string ExpectedRevision, string Action, string ProductKey, string ActivityKey, string Code, string Name, string Basis);
public record Revision(string Version, string ProductId, bool RecoveryPending = false);
public record Scan(string Id, string Activity, string Product, string? Time, string? Win, string Observation);
public record Candidate(string Id, string? PrizeType, string? Time, string? Status, string? Deleted, bool Eligible, string Observation);
public record UnitTrace(string Id, string Position, string BoxId, string CodeAlias, string Slot, int CodeCount, int SlotCount,
    List<Scan> Scans, List<Candidate> Winners);
public record Outbound(string Company, string CompanyName, string Product, string ProductName, string? ProductTime,
    string Task, string? Packed, string Sheet, string Status, string? Created, string? OutAt, string Line, string? LineTime, int Quantity,
    string Box, string BoxAlias, string Activity, string Link, List<UnitTrace> Units, string? UnifiedId,
    string Round, Dictionary<string, string> Inputs, string[] Alerts);
public record TraceSummary(int Companies, int Heads, int Lines, int Links, int Quantity, int Boxes, int Units, int Slots, int Scans,
    int Candidates, int Both);
public record TracePage(int Total, List<Outbound> Items, TraceSummary Summary, string[] Alerts);
public record TraceFilter(string? Activity = null, string? Product = null, string? Sheet = null, string? Code = null,
    string? Round = null, int Page = 1, int Size = 20);

/// <summary>In-process callers must use a context authorised for the current request.</summary>
public interface IProductTrace
{
    UnifiedDetails Detail(string id, int page = 1, int size = 20);
    TracePage Trace(TraceFilter query);
}
public interface ITestMapping
{
    Revision Change(ChangeInput input, Guid request);
}
