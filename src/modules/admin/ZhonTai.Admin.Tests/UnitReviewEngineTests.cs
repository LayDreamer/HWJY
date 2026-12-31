using System;
using System.Linq;
using System.Text.Json;
using ReviewCommand = HWJY.Data.Contracts.ReviewCommand;
using HWJY.Data.UnitReview;
using Xunit;

namespace ZhonTai.Admin.Tests;

[Trait("P0Gate", "Required"), Trait("A04", "Unit")]
public sealed class UnitReviewEngineTests
{
    private static UnitPublication First => SyntheticUnitPublication.Build("11", "21", false);

    private static UnitFact Line(string number) =>
        First.Facts.Single(x => x.SourceInstance == "SYN-A" && x.SourceKey == "LINE-" + number);

    // Construct a new, published version explicitly. Altering a caller's input alone must fail.
    private static UnitPublication Replace(UnitFact fact)
    {
        var snapshot = First;
        return snapshot with
        {
            Facts = snapshot.Facts.Select(x => x.SourceInstance == fact.SourceInstance &&
                x.SourceKey == fact.SourceKey ? fact : x).ToArray()
        };
    }

    private static void Pending(UnitResult result, string reason)
    {
        Assert.Equal(reason, result.Reason);
        Assert.Null(result.StandardQuantity);
        Assert.Null(result.StandardUnit);
    }

    [Theory]
    [InlineData(18, false)]
    [InlineData(12, true)]
    [InlineData(6, true)]
    public void Data02ReturnsUseEachHistoricalFactor(int factor, bool allowed)
    {
        var sale = Line("02");
        var first = Line("06");
        var next = first with { SourceKey = "NEXT", OccurredAt = first.OccurredAt.Value.AddHours(1) };
        var cut = next.OccurredAt.Value;
        var rule = First.Rules[1];
        var earlier = rule with { ValidUntil = cut };
        var later = rule with { ValidFrom = cut, Factor = factor, Version = "NEXT" };
        var p = First with { Facts = [next, sale, first], Rules = [later, earlier] };
        Assert.Equal(24m, UnitEngine.Compare(sale, p).StandardQuantity);
        foreach (var item in new[] { first, next })
        {
            if (allowed) Assert.Equal(item == first ? -12m : -factor, UnitEngine.Compare(item, p).StandardQuantity);
            else Pending(UnitEngine.Compare(item, p), "InvalidAdjustment");
        }
        foreach (var broken in new[] { next with { Spec = "?" }, next with { Quantity = -0.00001m },
            next with { Quantity = 1 }, next with { DocumentType = "Reversal" }, next with { EvidenceRef = "" } })
            Pending(UnitEngine.Compare(first, p with { Facts = [sale, first, broken] }), "InvalidAdjustment");
        Pending(UnitEngine.Compare(first, p with { Rules = [earlier] }), "InvalidAdjustment");
        Pending(UnitEngine.Compare(first, p with { Rules = [earlier, later, later] }), "InvalidAdjustment");
        Pending(UnitEngine.Compare(first, p with { Rules = [earlier, later with { StandardUnit = "升" }] }), "InvalidAdjustment");
    }

    [Fact]
    public void Data02FourPartialReturnsAndDuplicate()
    {
        var sale = Line("02");
        var rows = Enumerable.Range(1, 4).Select(i => Line("06") with { SourceKey = $"K{i}", Quantity = -0.5m }).ToArray();
        var p = First with { Facts = [.. rows, sale] };
        foreach (var row in rows) Assert.Equal(-6m, UnitEngine.Compare(row, p).StandardQuantity);
        Pending(UnitEngine.Compare(rows[0], p with { Facts = [sale, rows[0], rows[1], rows[1]] }), "InvalidAdjustment");
        foreach (var other in new[] { sale with { OrgId = "22" }, sale with { SubjectId = "12" },
            sale with { SourceVersion = "other" }, sale with { SourceInstance = "other" } })
            Pending(UnitEngine.Compare(rows[0], p with { Facts = [other, rows[0]] }), "InvalidAdjustment");
    }

    [Fact]
    public void OldAndNewUseOccurrenceNotTheLaterCommonObservation()
    {
        var old = Line("01");
        var current = Line("02");
        Assert.Equal(old.ObservedAt, current.ObservedAt);
        Assert.Equal("TEST-REF-01", old.EvidenceRef);
        Assert.Equal("00017", old.ProductCode);
        var left = UnitEngine.Evaluate(old);
        var right = UnitEngine.Evaluate(current);
        Assert.Equal("41001", left.ProductId);
        Assert.Equal(left.ProductId, right.ProductId);
        Assert.Equal("101", left.MappingVersion);
        Assert.Equal("SYN-U01", left.UnitRuleVersion);
        Assert.Equal("SYN-U02", right.UnitRuleVersion);
        Assert.Equal(12m, left.StandardQuantity);
        Assert.Equal(24m, right.StandardQuantity);
        Assert.Equal("瓶", left.StandardUnit);
        Assert.Equal("瓶", right.StandardUnit);
        Assert.Null(left.Reason);
        Assert.Null(right.Reason);
    }

    [Fact]
    public void ScopeSourceAndPhysicalKeysAreIndependentOfDisplayCodesAndNames()
    {
        var old = Line("01");
        var otherOrg = UnitEngine.Samples("12", "22", true).First();
        Assert.Equal(old.SourceKey, otherOrg.SourceKey);
        Assert.Equal(old.ProductCode, otherOrg.ProductCode);
        Assert.Equal("42001", UnitEngine.Evaluate(otherOrg).ProductId);
        Assert.NotEqual(UnitEngine.Evaluate(old).ProductId, UnitEngine.Evaluate(otherOrg).ProductId);
        var otherSpec = Line("04");
        Assert.Equal(old.ProductName, otherSpec.ProductName);
        Assert.NotEqual(old.Spec, otherSpec.Spec);
        var alternate = UnitEngine.Evaluate(otherSpec);
        Assert.Equal("41002", alternate.ProductId);
        Pending(alternate, "SameNameDifferentSpec");
        var otherSource = First.Facts.Single(x => x.SourceInstance == "SYN-B");
        Assert.Equal(old.SourceKey, otherSource.SourceKey);
        Pending(UnitEngine.Evaluate(otherSource), "MissingMapping");
        var stripped = old with { ProductCode = "17" };
        Pending(UnitEngine.Compare(stripped, Replace(stripped)), "MappingConflict");
    }

    [Fact]
    public void NoPublicationOrNonUniquePhysicalLineFailsClosed()
    {
        var row = Line("01");
        var published = First;
        Pending(UnitEngine.Compare(row, published with { Facts = [] }), "Unpublished");
        Pending(UnitEngine.Compare(row, published with { Facts = [row, row] }), "Unpublished");
        Pending(UnitEngine.Compare(row with { Quantity = 99m }, published), "Unpublished");
        Pending(UnitEngine.Compare(row with { SubjectId = "12" }, published), "Unpublished");
        Pending(UnitEngine.Compare(row with { OrgId = "22" }, published), "Unpublished");
        Pending(UnitEngine.Compare(row with { SourceVersion = "later" }, published), "Unpublished");
        Pending(UnitEngine.Compare(row with { Company = "other" }, published), "Unpublished");
        Pending(UnitEngine.Compare(row with { EvidenceRef = "" }, published), "MissingEvidence");
    }

    [Fact]
    public void MappingAndRuleOwnershipAreCheckedIndependently()
    {
        var row = Line("01");
        var p = First;
        var m = p.Mappings.First();
        var r = p.Rules.First();
        foreach (var alien in new[] { m with { SubjectId = "12" }, m with { OrgId = "22" },
            m with { SourceInstance = "SYN-B" }, m with { Company = "other" } })
            Pending(UnitEngine.Compare(row, p with { Mappings = [alien] }), "MissingMapping");
        foreach (var alien in new[] { r with { SubjectId = "12" }, r with { OrgId = "22" },
            r with { SourceInstance = "SYN-B" }, r with { SourceKey = "LINE-03" },
            r with { BatchId = "other" }, r with { Unit = "瓶" }, r with { ProductId = "other" },
            r with { Spec = "other" } })
            Pending(UnitEngine.Compare(row, p with { Rules = [alien] }), "MissingRule");
    }

    [Fact]
    public void HalfOpenIntervalsUseAnAbsoluteInstantIncludingTimeZoneOffsets()
    {
        var before = First.Rules[0];
        var after = First.Rules[1] with { BatchId = "OLD-01" };
        var original = Line("01");
        var at = original with { OccurredAt = before.ValidUntil.ToOffset(TimeSpan.FromHours(8)) };
        var prior = at with { OccurredAt = at.OccurredAt.Value.AddTicks(-10) };
        var start = at with { OccurredAt = before.ValidFrom };
        UnitResult Both(UnitFact fact) => UnitEngine.Compare(fact, Replace(fact) with { Rules = [before, after] });
        Assert.Equal(12m, Both(start).StandardQuantity);
        Assert.Equal(12m, Both(prior).StandardQuantity);
        Assert.Equal(24m, Both(at).StandardQuantity);
        Pending(UnitEngine.Compare(at, Replace(at)), "MissingRule");
        var invalid = before with { ValidFrom = before.ValidUntil };
        Pending(UnitEngine.Compare(original, First with { Rules = [invalid] }), "InvalidRule");
    }

    [Fact]
    public void MappingRevisionAlsoChangesAtItsExactUtcBoundary()
    {
        var row = Line("01");
        var map = First.Mappings[0];
        const string at = "2026-05-01 00:00:00.000000";
        var prior = map with { Row = map.Row with { Until = at } };
        var next = map with { Row = map.Row with { From = at, Revision = "105" } };
        var page = First with { Mappings = [next, prior] };
        Assert.Equal("105", UnitEngine.Compare(row, page).MappingVersion);
        Pending(UnitEngine.Compare(row, page with { Mappings = [prior] }), "MissingMapping");
        Pending(UnitEngine.Compare(row, page with { Mappings = [map, next] }), "MappingConflict");
        var broken = map with { Row = map.Row with { From = "unknown" } };
        Pending(UnitEngine.Compare(row, page with { Mappings = [broken] }), "InvalidMapping");
        var noBasis = map with { Row = map.Row with { Basis = "" } };
        Pending(UnitEngine.Compare(row, page with { Mappings = [noBasis] }), "InvalidMapping");
    }

    [Theory]
    [InlineData("03", "MissingRule")]
    [InlineData("04", "SameNameDifferentSpec")]
    [InlineData("07", "MissingTime")]
    [InlineData("08", "MissingSpec")]
    [InlineData("09", "MissingUnit")]
    [InlineData("10", "ZeroQuantity")]
    [InlineData("11", "NegativeSale")]
    [InlineData("12", "MappingConflict")]
    [InlineData("13", "RuleOverlap")]
    [InlineData("14", "RoundingPending")]
    public void PendingLinesNeverContributeAZero(string number, string reason)
    {
        var result = UnitEngine.Evaluate(Line(number));
        Pending(result, reason);
        Assert.Equal(number == "03", result.CanSupplement);
    }

    [Fact]
    public void EmptyUnitsOnBothSidesAreNotAnIdentityConversion()
    {
        var fact = Line("09") with { Unit = "" };
        var empty = First.Rules[0] with { Unit = "", StandardUnit = "" };
        Pending(UnitEngine.Compare(fact, Replace(fact) with { Rules = [empty] }), "MissingUnit");
        var unknownTarget = First.Rules[0] with { StandardUnit = " " };
        Pending(UnitEngine.Compare(Line("01"), First with { Rules = [unknownTarget] }), "InvalidRule");
    }

    [Fact]
    public void MissingOutOfRangeAndUnapprovedRoundingAreDifferent()
    {
        var row = Line("01");
        UnitResult Recheck(UnitFact fact) => UnitEngine.Compare(fact, Replace(fact));
        Pending(Recheck(row with { Quantity = null }), "MissingQuantity");
        Pending(Recheck(row with { Quantity = decimal.MaxValue }), "QuantityRange");
        Pending(Recheck(row with { Quantity = 99_999_999_999_999m }), "QuantityRange");
        Pending(Recheck(row with { Quantity = 1.00001m }), "RoundingPending");
        Pending(Recheck(row with { DocumentType = "?" }), "UnknownDocument");
        Assert.Equal(3m, Recheck(row with { Quantity = 0.5m }).StandardQuantity);
        var draft = First.Rules[0] with { Approved = false };
        Pending(UnitEngine.Compare(row, First with { Rules = [draft] }), "RulePending");
        Pending(UnitEngine.Compare(row, First with { Rules = [draft with { Approved = true, Basis = "" }] }), "InvalidRule");
    }

    [Fact]
    public void NegativeAdjustmentsRequireOneMatchingSaleAndCannotOverReverse()
    {
        var reversal = Line("05");
        var partialReturn = Line("06");
        Assert.Equal(-12m, UnitEngine.Evaluate(reversal).StandardQuantity);
        Assert.Equal(-12m, UnitEngine.Evaluate(partialReturn).StandardQuantity);
        foreach (var wrong in new[] { reversal with { OriginalLine = null }, reversal with { OriginalLine = "LINE-02" },
            reversal with { Quantity = -1m }, reversal with { Quantity = 2m },
            partialReturn with { Quantity = -3m }, partialReturn with { OccurredAt = Line("02").OccurredAt.Value.AddDays(-1) } })
            Pending(UnitEngine.Compare(wrong, Replace(wrong)), "InvalidAdjustment");
        var duplicate = reversal with { SourceKey = "EXTRA" };
        Pending(UnitEngine.Compare(reversal, First with { Facts = [.. First.Facts, duplicate] }), "InvalidAdjustment");
    }

    [Fact]
    public void AReversalMustOffsetTheOriginalProductAndQuantityEvenAcrossRevisionBoundaries()
    {
        var sale = Line("01");
        var reversal = Line("05");
        var publication = First;
        var originalRule = publication.Rules[0];
        var boundary = reversal.OccurredAt.Value;
        var before = originalRule with { ValidUntil = boundary };
        var after = originalRule with { ValidFrom = boundary, Factor = 5m, Version = "NEXT" };
        var changedRate = publication with { Rules = [before, after] };
        Assert.Equal(12m, UnitEngine.Compare(sale, changedRate).StandardQuantity);
        Pending(UnitEngine.Compare(reversal, changedRate), "InvalidAdjustment");

        var map = publication.Mappings[0];
        const string moment = "2026-05-02 00:00:00.000000";
        var previous = map with { Row = map.Row with { Until = moment } };
        var reassigned = map with { Row = map.Row with { From = moment, Revision = "900", UnifiedId = "49999" } };
        var changedProduct = publication with
        {
            Mappings = [previous, reassigned],
            Rules = [originalRule, originalRule with { ProductId = "49999" }]
        };
        Pending(UnitEngine.Compare(reversal, changedProduct), "InvalidAdjustment");
    }

    [Fact]
    public void ReimportAndReplayAreDeterministicOnlyTheScopedGapChanges()
    {
        var rows = UnitEngine.Samples("11", "21", false);
        var replay = UnitEngine.Samples("11", "21", false);
        Assert.Equal(15, rows.Count);
        Assert.Equal(rows.ToArray(), replay.ToArray());
        Assert.Equal(15, rows.Concat(replay).DistinctBy(x =>
            (x.SubjectId, x.OrgId, x.Company, x.SourceInstance, x.SourceKey, x.SourceVersion)).Count());
        var before = rows.Select(x => UnitEngine.Evaluate(x)).ToArray();
        Assert.Equal(4, before.Count(x => x.StandardQuantity.HasValue));
        Assert.Equal(11, before.Count(x => x.StandardQuantity == null));
        Assert.Equal(12m, before.Sum(x => x.StandardQuantity));
        var gap = Line("03");
        var trial = UnitEngine.Supplement(gap, 9m, "SYN-TRIAL-01", "TEST-PROOF-01");
        var after = rows.Select(x => UnitEngine.Evaluate(x, x == gap ? trial : null)).ToArray();
        var changed = rows.Where((_, i) => before[i] != after[i]).ToArray();
        Assert.Equal(gap, Assert.Single(changed));
        Assert.Equal(5, after.Count(x => x.StandardQuantity.HasValue));
        Assert.Equal(30m, after.Sum(x => x.StandardQuantity));
        var result = UnitEngine.Evaluate(gap, trial);
        Assert.Equal("SYN-TRIAL-01", result.UnitRuleVersion);
        Assert.Equal(18m, result.StandardQuantity);
        Assert.Equal(UnitEngine.Evaluate(gap, trial), result);
        Pending(UnitEngine.Evaluate(gap), "MissingRule");
        foreach (var fact in rows)
        {
            Assert.Equal(fact, JsonSerializer.Deserialize<UnitFact>(JsonSerializer.Serialize(fact)));
            var original = UnitEngine.Evaluate(fact);
            Assert.Equal(original, JsonSerializer.Deserialize<UnitResult>(JsonSerializer.Serialize(original)));
        }
        Assert.Equal(trial, JsonSerializer.Deserialize<UnitRule>(JsonSerializer.Serialize(trial)));
    }

    [Fact]
    public void TrialCannotReplaceRulesCoverOtherLinesOrSkipIndependentEvidence()
    {
        var gap = Line("03");
        var old = Line("01");
        var trial = UnitEngine.Supplement(gap, 9m, "trial", "proof");
        Assert.Throws<ArgumentException>(() => UnitEngine.Supplement(old, 9m, "trial", "proof"));
        Assert.Throws<ArgumentException>(() => UnitEngine.Supplement(gap, 9m, "trial", ""));
        foreach (var factor in new[] { -1m, 0m, 1.5m, 10000m })
            Assert.Throws<ArgumentException>(() => UnitEngine.Supplement(gap, factor, "trial", "proof"));
        Assert.Throws<ArgumentException>(() => UnitEngine.Evaluate(old, trial));
        Assert.Throws<ArgumentException>(() => UnitEngine.Evaluate(gap, trial with { SourceKey = null }));
        Assert.Throws<ArgumentException>(() => UnitEngine.Evaluate(gap, trial with { Approved = false }));
        var later = trial with { ValidFrom = trial.ValidFrom.AddHours(1) };
        var conflict = UnitEngine.Compare(gap, First with { Rules = [.. First.Rules, later] });
        Pending(conflict, "MissingRule");
        Assert.False(conflict.CanSupplement);
    }

    [Fact]
    public void DifferentReviewerThenReplayProducesOneNewVersionAndRequiresAdoptionEvidence()
    {
        var line = Line("03");
        var initial = ReviewState.Initial(line);
        var proposal = initial.Advance(line, "propose", new("21", "3", 1, "TEST-AAA", "9", "convert"), 100);
        Assert.Equal("Submitted", proposal.Status);
        var approval = new ReviewCommand("21", "3", 2, "TEST-BBB", null, "approve");
        Assert.Equal("Self", Assert.Throws<ReviewFault>(() =>
            proposal.Advance(line, "review", approval, 100)).Message);
        var reviewed = proposal.Advance(line, "review", approval, 101);
        Assert.Equal("Reviewed", reviewed.Status);
        var queued = reviewed.Advance(line, "queue", new("21", "3", 3), 101);
        Assert.Equal("Queued", queued.Status);
        Pending(queued.Result, "MissingRule");
        var applied = queued.Advance(line, "replay", new("21", "3", 4), 101);
        Assert.Equal("Awaiting", applied.Status);
        Assert.Equal(18m, applied.Result.StandardQuantity);
        Assert.Equal("TEST-AAA", applied.Result.Rule.Basis);
        Assert.Equal(5, applied.Version);
        Assert.Throws<ReviewFault>(() => applied.Advance(line, "adopt", new("21", "3", 5, Decision: "simulate"), 101));
        Assert.Throws<ReviewFault>(() => applied.Advance(line, "adopt", new("21", "3", 5, "TEST-CCC", Decision: "dispose"), 101));
        var closed = applied.Advance(line, "adopt", new("21", "3", 5, "TEST-CCC", Decision: "simulate"), 101);
        Assert.Equal("Closed", closed.Status);
        Assert.Equal("simulate", closed.Adoption);
        Assert.Equal("TEST-CCC", closed.AdoptionRef);
        Assert.Equal("Stale", Assert.Throws<ReviewFault>(() => closed.Advance(line, "replay", new("21", "3", 4), 101)).Message);
        Assert.Equal(6, closed.Version);
        Pending(initial.Result, "MissingRule");
    }

    [Fact]
    public void RejectionRestoresPendingAndAnOldApprovalCannotApplyToNewEvidence()
    {
        var line = Line("03");
        var state = ReviewState.Initial(line);
        var submitted = state.Advance(line, "propose", new("21", "3", 1, "TEST-ONE", "7"), 100);
        var rejected = submitted.Advance(line, "review", new("21", "3", 2, "TEST-TWO", Decision: "reject"), 101);
        Assert.Equal("Pending", rejected.Status);
        Assert.Null(rejected.ProposalRef);
        var retry = rejected.Advance(line, "propose", new("21", "3", 3, "TEST-NEW", "10"), 100);
        Assert.Equal("Stale", Assert.Throws<ReviewFault>(() => retry.Advance(line, "review",
            new("21", "3", 2, "TEST-OLD", Decision: "approve"), 101)).Message);
        Assert.Equal("TEST-NEW", retry.ProposalRef);
        Pending(retry.Result, "MissingRule");
    }

    [Fact]
    public void ComplianceDispositionCannotInventAStandardQuantity()
    {
        var line = Line("09");
        var state = ReviewState.Initial(line);
        Assert.Equal("Input", Assert.Throws<ReviewFault>(() =>
            state.Advance(line, "propose", new("21", "9", 1, "TEST-BAD", "8", "convert"), 100)).Message);
        var proposed = state.Advance(line, "propose", new("21", "9", 1, "TEST-ONE", Decision: "dispose"), 100);
        var reviewed = proposed.Advance(line, "review", new("21", "9", 2, "TEST-TWO", Decision: "approve"), 101);
        var queued = reviewed.Advance(line, "queue", new("21", "9", 3), 101);
        var applied = queued.Advance(line, "replay", new("21", "9", 4), 101);
        Assert.Throws<ReviewFault>(() => applied.Advance(line, "adopt", new("21", "9", 5, "TEST-END", Decision: "simulate"), 101));
        var closed = applied.Advance(line, "adopt", new("21", "9", 5, "TEST-END", Decision: "dispose"), 101);
        Assert.Equal("Closed", closed.Status);
        Assert.Equal("dispose", closed.Adoption);
        Pending(closed.Result, "MissingUnit");
    }

    [Fact]
    public void ValidationRejectsUnboundedFactorsFreeTextAndInvalidKeys()
    {
        var validator = new ReviewValidator();
        var command = new ReviewCommand("21", "3", 1, "TEST-PROOF", "9999", "convert");
        Assert.True(validator.Validate(command).IsValid);
        foreach (var invalid in new[] { command with { Id = "00" }, command with { ExpectedVersion = 0 },
            command with { EvidenceRef = "free text" }, command with { Factor = "0" },
            command with { Factor = "1.5" }, command with { Factor = "10000" }, command with { Factor = "9\n" } })
            Assert.False(validator.Validate(invalid).IsValid);
    }
}
