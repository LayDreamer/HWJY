namespace HWJY.Data.Contracts;

/// <summary>Local v1. Caller identity comes from the authenticated request, never these assertions.</summary>
public interface IUnitReviewLookup
{
    Task<ReviewRow> LookupAsync(ReviewLookup input);
}

public sealed record ReviewScope(string SubjectId, string OrgId, string OrgName, string[] Actions);
public sealed record ReviewFilter(string ExpectedOrgId, string? SourceInstance = null, string? Reason = null,
    string? BatchId = null, int Page = 1, int Size = 20);
public sealed record ReviewKey(string ExpectedOrgId, string Id);
public sealed record ReviewLookup(string SubjectId, string OrgId, string SourceInstance, string SourceKey,
    string ProductCode, string BatchId, string? OccurredAt, string? Quantity, string? Unit, int? Version = null);
public sealed record ReviewImport(string ExpectedOrgId);
public sealed record ReviewCommand(string ExpectedOrgId, string Id, int ExpectedVersion,
    string? EvidenceRef = null, string? Factor = null, string? Decision = null);
public sealed record ReviewReceipt(int Affected, int Version, string Status);

/// <summary>Quantities are invariant decimal text. A null standard quantity is never zero.</summary>
public sealed record ReviewRow(
    string Id, string SubjectId, string OrgId, string SourceInstance, string Company, string SourceKey,
    string ProductCode, string ProductName, string? Spec, string BatchId, string? OccurredAt, string ObservedAt,
    string? Quantity, string? Unit, string DocumentType, string EvidenceRef, string SourceVersion, string ProductKey,
    string? OriginalLine, string? ProductId, string? MappingVersion, string? UnitRuleVersion, string? StandardQuantity,
    string? StandardUnit, string? Reason, string? Factor, string? ValidFrom, string? ValidUntil, string? Basis,
    string Status, int Version, bool CanSupplement, string? ProposalRef, string? ProposedFactor, bool Disposal,
    bool OwnProposal, string? AdoptionRef, string? Adoption);
public sealed record ReviewEvent(int Version, string Action, string At, string? EvidenceRef, string? Decision,
    ReviewRow? Before, ReviewRow After);
public sealed record ReviewDetail(ReviewRow Row, List<ReviewEvent> History);
public sealed record ReviewTotal(string ProductId, string StandardQuantity, string StandardUnit, string SourceInstance);
public sealed record ReviewBoard(int Total, int Comparable, int Incomparable, ReviewTotal[] Totals, string[] Sources,
    string[] Reasons, string[] Batches, List<ReviewRow> Items);
