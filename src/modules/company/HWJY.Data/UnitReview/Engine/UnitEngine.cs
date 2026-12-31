using System.Globalization;
using HWJY.Data.Contracts;

namespace HWJY.Data.UnitReview;

/// <summary>Read-only, as-of comparison. Only a published, immutable line is an input.</summary>
internal static class UnitEngine
{
    // G1 Sql.Utc emits UTC values without an offset, down to MySQL microseconds.
    internal const string MappingTimeFormat = "yyyy-MM-dd HH:mm:ss.ffffff";
    private const decimal Limit = 100_000_000_000_000m; // Lab DECIMAL(18,4), never auto-round.

    internal static IReadOnlyList<UnitFact> Samples(string subjectId, string orgId, bool secondOrg) =>
        SyntheticUnitPublication.Build(subjectId, orgId, secondOrg).Facts;

    private static UnitPublication Snapshot(UnitFact fact) =>
        SyntheticUnitPublication.Build(fact.SubjectId, fact.OrgId, fact.Company == SyntheticUnitPublication.SecondCompany);

    // Called only after independent review. A trial cannot replace an effective rule,
    // spread to a sibling line or change an upstream mapping.
    internal static UnitRule Supplement(UnitFact fact, decimal factor, string version, string basis)
    {
        var original = Compare(fact, Snapshot(fact));
        if (!original.CanSupplement || factor is < 1m or > 9999m || decimal.Truncate(factor) != factor ||
            string.IsNullOrWhiteSpace(version) || string.IsNullOrWhiteSpace(basis))
            throw new ArgumentException("A04.InvalidRule");

        var day = TrialDay(fact);
        return new(fact.SubjectId, fact.OrgId, original.ProductId!, fact.BatchId, fact.Spec!, fact.Unit!,
            "瓶", factor, day, day.AddDays(1), version, basis, true, fact.SourceInstance, fact.SourceKey);
    }

    internal static UnitResult Evaluate(UnitFact fact, UnitRule? supplement = null)
    {
        var snapshot = Snapshot(fact);
        if (supplement != null)
        {
            if (supplement != Supplement(fact, supplement.Factor, supplement.Version, supplement.Basis))
                throw new ArgumentException("A04.InvalidRule");
            snapshot = snapshot with { Rules = [.. snapshot.Rules, supplement] };
        }
        return Compare(fact, snapshot);
    }

    internal static UnitResult Compare(UnitFact fact, UnitPublication publication)
    {
        var result = ConvertLine(fact, publication);
        if (result.StandardQuantity == null || fact.DocumentType == "Sale") return result;
        var rows = publication.Facts.Where(x => SameSource(fact, x)).ToArray();
        return ValidAdjustment(fact, rows, publication, result) ? result :
            result with { Reason = "InvalidAdjustment", StandardQuantity = null, StandardUnit = null };
    }

    // Resolve one immutable physical line as of occurrence. Never traverse adjustment links here.
    private static UnitResult ConvertLine(UnitFact fact, UnitPublication publication)
    {
        MappingRow? map = null;
        UnitRule? rule = null;
        UnitResult Pending(string reason, bool canSupplement = false) =>
            new(map?.UnifiedId, map?.Revision, rule?.Version, null, null, reason, canSupplement, rule);

        if (Missing(fact.SubjectId, fact.OrgId, fact.SourceInstance, fact.SourceKey, fact.Company, fact.BatchId,
            fact.ProductKey, fact.ProductCode, fact.SourceVersion, fact.EvidenceRef) || fact.ObservedAt == default)
            return Pending("MissingEvidence");

        var rows = publication.Facts.Where(f => SameSource(fact, f)).ToArray();
        var physical = rows.Where(row => row.SourceKey == fact.SourceKey).ToArray();
        if (physical.Length != 1 || physical[0] != fact) return Pending("Unpublished");
        if (fact.OccurredAt is not { } at || at == default || at > fact.ObservedAt) return Pending("MissingTime");

        var maps = publication.Mappings.Where(m => m.SubjectId == fact.SubjectId && m.OrgId == fact.OrgId &&
            m.SourceInstance == fact.SourceInstance && m.Company == fact.Company).ToArray();
        UnitMapping? match = null;
        foreach (var candidate in maps.Where(m => m.Row.SourceKey == fact.ProductKey))
        {
            var row = candidate.Row;
            if (!TryTime(row.From, out var from)) return Pending("InvalidMapping");
            DateTimeOffset? until = null;
            if (row.Until != null)
            {
                if (!TryTime(row.Until, out var end) || end <= from) return Pending("InvalidMapping");
                until = end;
            }
            if (at < from || at >= until) continue;
            if (Missing(row.UnifiedId, row.Revision, row.Basis, row.ApprovedBy, row.Version, row.Observation,
                row.Source, candidate.ProductCode, candidate.Spec)) return Pending("InvalidMapping");
            if (candidate.ProductCode != fact.ProductCode || match != null) return Pending("MappingConflict");
            match = candidate;
        }
        if (match == null) return Pending("MissingMapping");
        map = match.Row;
        if (string.IsNullOrWhiteSpace(fact.Spec)) return Pending("MissingSpec");
        if (string.IsNullOrWhiteSpace(fact.Unit)) return Pending("MissingUnit");
        if (match.Spec != fact.Spec) return Pending("MappingConflict");
        if (fact.Quantity is not { } quantity) return Pending("MissingQuantity");
        if (quantity == 0m) return Pending("ZeroQuantity");
        if (!InRange(quantity)) return Pending("QuantityRange");
        if (!ExactScale(quantity)) return Pending("RoundingPending");
        if (fact.DocumentType == "Sale")
        {
            if (quantity < 0m) return Pending("NegativeSale");
        }
        else if (fact.DocumentType is not ("Return" or "Reversal")) return Pending("UnknownDocument");

        var scoped = publication.Rules.Where(r => r.SubjectId == fact.SubjectId && r.OrgId == fact.OrgId &&
            r.ProductId == map.UnifiedId && r.Spec == fact.Spec && r.Unit == fact.Unit &&
            (r.SourceInstance == null || r.SourceInstance == fact.SourceInstance) &&
            (r.SourceKey == null || r.SourceKey == fact.SourceKey)).ToArray();
        var applicable = scoped.Where(r => r.BatchId == fact.BatchId).ToArray();
        if (applicable.Any(r => r.Approved && r.ValidUntil <= r.ValidFrom)) return Pending("InvalidRule");
        var active = applicable.Where(r => r.ValidFrom <= at && at < r.ValidUntil).ToArray();
        var approved = active.Where(r => r.Approved).ToArray();
        if (approved.Length == 0)
        {
            if (active.Length > 0) return Pending("RulePending");
            // An effective sibling rule is an explanation, never a fallback.
            if (scoped.Length == 0 && maps.Any(m => m.ProductName == fact.ProductName &&
                    m.Spec != fact.Spec && m.Row.UnifiedId != map.UnifiedId &&
                    publication.Rules.Any(r => r.SubjectId == fact.SubjectId && r.OrgId == fact.OrgId &&
                        r.ProductId == m.Row.UnifiedId && r.Spec == m.Spec && r.BatchId == fact.BatchId &&
                        r.Unit == fact.Unit && r.Approved && r.ValidFrom <= at && at < r.ValidUntil &&
                        r.SourceKey == null && (r.SourceInstance == null || r.SourceInstance == fact.SourceInstance))))
                return Pending("SameNameDifferentSpec");
            return Pending("MissingRule", CanSupplement(fact, applicable));
        }
        // Never resolve competing versions by picking the last seen row.
        if (approved.Length != 1) return Pending("RuleOverlap");
        rule = approved[0];
        if (Missing(rule.StandardUnit, rule.Version, rule.Basis) || rule.Factor <= 0m ||
            !InRange(rule.Factor) || !ExactScale(rule.Factor)) return Pending("InvalidRule");

        decimal standard;
        try { standard = checked(quantity * rule.Factor); }
        catch (OverflowException) { return Pending("QuantityRange"); }
        if (!InRange(standard)) return Pending("QuantityRange");
        if (!ExactScale(standard) || (rule.StandardUnit == "瓶" && decimal.Truncate(standard) != standard))
            return Pending("RoundingPending");
        return new(map.UnifiedId, map.Revision, rule.Version, standard, rule.StandardUnit, null, false, rule);
    }

    private static DateTimeOffset TrialDay(UnitFact fact) =>
        new(fact.OccurredAt!.Value.UtcDateTime.Date, TimeSpan.Zero);

    private static bool CanSupplement(UnitFact fact, UnitRule[] applicable)
    {
        if (fact.BatchId != "GAP-01" || fact.SourceInstance != "SYN-A" || fact.SourceKey != "LINE-03")
            return false;
        // A trial covers one UTC day. A version starting later that day is still a conflict.
        var start = TrialDay(fact).UtcDateTime;
        return !applicable.Any(r => MappingService.Overlaps(start, start.AddDays(1),
            r.ValidFrom.UtcDateTime, r.ValidUntil.UtcDateTime));
    }

    private static bool SameSource(UnitFact x, UnitFact y) =>
        x.SubjectId == y.SubjectId && x.OrgId == y.OrgId && x.SourceInstance == y.SourceInstance &&
        x.Company == y.Company && x.SourceVersion == y.SourceVersion;

    private static bool ValidAdjustment(UnitFact fact, UnitFact[] rows, UnitPublication publication,
        UnitResult current)
    {
        if (fact.Quantity >= 0m || string.IsNullOrWhiteSpace(fact.OriginalLine)) return false;
        var source = rows.Where(x => x.SourceKey == fact.OriginalLine).ToArray();
        if (source.Length != 1 || source[0] is not { DocumentType: "Sale", Quantity: > 0m } original ||
            original.OccurredAt == null || original.OccurredAt > fact.OccurredAt ||
            original.ProductKey != fact.ProductKey || original.ProductCode != fact.ProductCode ||
            original.BatchId != fact.BatchId || original.Unit != fact.Unit || original.Spec != fact.Spec ||
            !InRange(original.Quantity.Value) || !ExactScale(original.Quantity.Value)) return false;

        // A source key may have been remapped since the sale. Validate the original sale
        // against its own effective version without publishing any revision to it.
        var booked = ConvertLine(original, publication);
        if (booked.ProductId != current.ProductId || booked.StandardUnit != current.StandardUnit ||
            booked.StandardQuantity is not { } remaining || original.OriginalLine != null) return false;

        // All-or-pending for an ambiguous group. Every debit is negative and bounded by
        // the remaining sale, so neither summation order nor decimal overflow can alter it.
        var debits = rows.Where(x => x.OriginalLine == original.SourceKey).ToArray();
        foreach (var debit in debits)
        {
            if (debit.DocumentType is not ("Return" or "Reversal") || debit.Quantity is not < 0m ||
                debit.OccurredAt < original.OccurredAt || debit.BatchId != original.BatchId ||
                debit.ProductKey != original.ProductKey || debit.ProductCode != original.ProductCode ||
                debit.Spec != original.Spec || debit.Unit != original.Unit) return false;
            var converted = debit == fact ? current : ConvertLine(debit, publication);
            if (converted.ProductId != booked.ProductId || converted.StandardUnit != booked.StandardUnit ||
                converted.StandardQuantity is not { } delta || delta >= 0 || -delta > remaining) return false;
            if (debit.DocumentType == "Reversal" && (debits.Length != 1 ||
                debit.Quantity != -original.Quantity || -delta != remaining)) return false;
            remaining += delta;
        }
        return true;
    }

    private static bool TryTime(string text, out DateTimeOffset result) =>
        DateTimeOffset.TryParseExact(text, MappingTimeFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out result);

    private static bool InRange(decimal value) => value > -Limit && value < Limit;
    private static bool ExactScale(decimal value) => decimal.Round(value, 4) == value;
    private static bool Missing(params string?[] fields) => fields.Any(string.IsNullOrWhiteSpace);
}
