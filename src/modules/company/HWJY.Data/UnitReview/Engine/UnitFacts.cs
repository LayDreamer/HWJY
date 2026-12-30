using HWJY.Data.Contracts;

namespace HWJY.Data.UnitReview;

// SourceKey identifies the physical document line. ProductKey is the separate G1 product key.
// Missing fields survive the trip to storage. Never use ObservedAt as the business time.
internal sealed record UnitFact(
    string SubjectId, string OrgId, string SourceInstance, string Company, string SourceKey,
    string ProductCode, string ProductName, string? Spec, string BatchId,
    DateTimeOffset? OccurredAt, DateTimeOffset ObservedAt, decimal? Quantity, string? Unit,
    string DocumentType, string EvidenceRef, string SourceVersion, string ProductKey, string? OriginalLine = null);

internal sealed record UnitRule(
    string SubjectId, string OrgId, string ProductId, string BatchId, string Spec, string Unit,
    string StandardUnit, decimal Factor, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil,
    string Version, string Basis, bool Approved, string? SourceInstance = null, string? SourceKey = null);

internal sealed record UnitResult(
    string? ProductId, string? MappingVersion, string? UnitRuleVersion, decimal? StandardQuantity,
    string? StandardUnit, string? Reason, bool CanSupplement, UnitRule? Rule);

// MappingRow.Source is the G1 alias. Company, instance and ownership must be supplied by
// the authorised publication context, not inferred from the display code or the alias.
internal sealed record UnitMapping(
    string SubjectId, string OrgId, string SourceInstance, string Company,
    string ProductCode, string ProductName, string Spec, MappingRow Row);

internal sealed record UnitPublication(
    IReadOnlyList<UnitFact> Facts, IReadOnlyList<UnitMapping> Mappings, IReadOnlyList<UnitRule> Rules);
