#nullable enable
using System;
using System.Linq;
using HWJY.Marketing.Stocktake;
using Xunit;
using static HWJY.Marketing.Stocktake.StockRules;

namespace ZhonTai.Admin.Tests.Stocktake;

[Trait("P0Gate", "Required"), Trait("Stocktake", "Domain")]
public sealed class StockRulesTests
{
    private static Plan Scope(string warehouse = "W01") => new("first", "finished", "2026-12", "V1",
        warehouse, "B01", "00017", "OLD-01", "2026-12-20T23:59:59+08:00", "TEST-REF-01");
    private static Snapshot Frozen(Plan plan) => Freeze(plan, "101", "201");
    private static ReportInput Report(params CountLine[] lines) => new("201", "30", 1, lines, "TEST-REF-01", "");
    private static CountLine Batch(int quantity, string unit = "瓶") => new("batch", quantity, unit);
    private static CountLine Scan(string code, string unit = "瓶") => new("code", 1, unit, code);
    private static void Fails(string code, string field, Action action)
    {
        var failure = Assert.Throws<StockFault>(action);
        Assert.Equal(code, failure.Code);
        Assert.Equal(field, failure.Field);
    }

    [Fact]
    public void ReturnedRoutineCorrectionCannotDropEvidenceWhenRestoringTheBookQuantity()
    {
        var plan = Scope("W02") with { Cycle = "month" };
        var snapshot = Frozen(plan);
        var first = Count(plan, snapshot, Report(Batch(16)) with { Reason = "破损" }, null);
        var missing = Report(Batch(17)) with { EvidenceRef = "" };
        var returned = Count(plan, snapshot, missing, first);
        Assert.NotEmpty(returned.Alerts);
        var repeated = Count(plan, snapshot, missing, returned);
        Assert.NotEmpty(repeated.Alerts);
        var complete = Count(plan, snapshot, Report(Batch(17)) with { Reason = "复点" }, repeated);
        Assert.Empty(complete.Alerts);
        Assert.Equal(0, complete.Difference);
    }

    [Fact]
    public void OrganizationSubjectAndSpecificationArePartOfStableIdentity()
    {
        Plan plan = Scope();
        var a = Frozen(plan);
        Snapshot[] others = [Freeze(plan, "101", "202"), Freeze(plan, "102", "201"),
            Frozen(plan with { ProductCode = "00018" })];
        Assert.Equal("00017", a.SourceKey);
        foreach (var other in others)
        {
            Assert.NotEqual(a.ProductId, other.ProductId);
            Assert.NotEqual(a.ScopeKey, other.ScopeKey);
        }
        Assert.Equal(a.ProductId, Frozen(plan with { BatchId = "NEW-01" }).ProductId);
        Fails("SCOPE", "expectedOrgId", () => Freeze(plan, "", "201"));
        Fails("SCOPE", "expectedOrgId", () => Freeze(plan, "101", ""));
    }

    [Theory]
    [InlineData("2025-12-31T16:00:00Z", "2026-01", "NC")]
    [InlineData("2026-06-30T23:59:59.999+08:00", "2026-06", "NC")]
    [InlineData("2026-06-30T16:00:00Z", "2026-07", "EAS")]
    [InlineData("2026-12-31T23:59:59+08:00", "2026-12", "EAS")]
    public void APeriodLocksExactlyOneAccountingSource(string cutoff, string period, string authority)
    {
        var source = Frozen(Scope() with { Cutoff = cutoff, Period = period });
        Assert.Equal(authority, source.Authority);
        Assert.Equal(100, source.Book);
    }

    [Theory]
    [InlineData("2025-12-31T15:59:59Z")]
    [InlineData("2026-12-31T16:00:00Z")]
    [InlineData("2026-12-20T15:00:00")]
    [InlineData("2026-12-20")]
    public void NoImplicitTimezoneOrOutsideValidity(string cutoff) =>
        Fails("CUTOFF", "plan.cutoff", () => Frozen(Scope() with { Cutoff = cutoff }));

    [Fact]
    public void PlanDomainAndReferencesAreClosed()
    {
        var plan = Scope();
        Fails("PERIOD", "plan.period", () => Frozen(plan with { Period = "2026-11" }));
        Fails("CYCLE", "plan.cycle", () => Frozen(plan with { Cycle = "other" }));
        Fails("CATEGORY", "plan.category", () => Frozen(plan with { Category = "new" }));
        Fails("SCOPE_VERSION", "plan.scopeVersion", () => Frozen(plan with { ScopeVersion = "V0" }));
        Fails("WAREHOUSE", "plan.warehouse", () => Frozen(plan with { Warehouse = "W12" }));
        Fails("BIN", "plan.bin", () => Frozen(plan with { Bin = "B03" }));
        Fails("BATCH", "plan.batchId", () => Frozen(plan with { BatchId = "NEW-02" }));
        Fails("PRODUCT", "plan.productCode", () => Frozen(plan with { ProductCode = "17" }));
        Fails("PLAN_EVIDENCE", "plan.evidenceRef", () => Frozen(plan with { EvidenceRef = "TEST-REF-00" }));
    }

    [Theory]
    [InlineData("OLD-01", 6)]
    [InlineData("NEW-01", 12)]
    public void OriginalBatchRuleControlsPackagingAndCount(string batch, int size)
    {
        var plan = Scope() with { BatchId = batch };
        var snapshot = Frozen(plan);
        var result = Count(plan, snapshot, Report(Scan("BOX-01", "箱"), Batch(2, "箱"), Batch(1, "盒")), null);
        Assert.Equal(size, result.Coded);
        Assert.Equal(2 * size + 1, result.Batch);
        Assert.Equal(3 * size + 1, result.Total);
        Assert.Equal(size, result.PhysicalIds.Distinct().Count());
    }

    [Fact]
    public void MissingOrReplacedRuleCannotBecomeAnImplicitBottleRate()
    {
        var plan = Scope() with { BatchId = "NO-RULE" };
        var snapshot = Frozen(plan);
        Assert.False(Compare(plan, snapshot, null, false).Eligible);
        Fails("UNIT_RULE", "lines[0].unit", () => Count(plan, snapshot, Report(Batch(1, "箱")), null));
        var old = Scope();
        var changed = Frozen(old) with { UnitRuleVersion = "A04-NEW-12" };
        Fails("UNIT_RULE", "lines[0].unit", () => Count(old, changed, Report(Batch(1, "箱")), null));
    }

    [Theory]
    [InlineData("BOX-01", "箱", "PACK-01", "盒")]
    [InlineData("BOX-01", "箱", "BOT-06", "瓶")]
    [InlineData("BOX-02", "箱", "BOT-07", "瓶")]
    [InlineData("PACK-01", "盒", "BOT-01", "瓶")]
    [InlineData("BOT-01", "瓶", "BOT-01", "瓶")]
    public void OverlappingPackagesFailTheWholeSubmission(string first, string firstUnit, string second, string secondUnit)
    {
        var plan = Scope();
        Fails("DUPLICATE_ITEM", "lines[1].code", () => Count(plan, Frozen(plan),
            Report(Scan(first, firstUnit), Scan(second, secondUnit)), null));
    }

    [Fact]
    public void TenBottlesWithEightTraceableAndTwoUncoded()
    {
        var plan = Scope();
        var snapshot = Frozen(plan);
        var input = Report(Scan("BOX-01", "箱"), Scan("BOT-07"), Scan("PACK-08", "盒"),
            new CountLine("uncoded", 2, "瓶")) with { Reason = "无码登记" };
        var original = Count(plan, snapshot, input, null);
        Assert.Equal((10, 8, 0, 2), (original.Total, original.Coded, original.Batch, original.Uncoded));
        Assert.Equal(8, original.PhysicalIds.Length);
        Assert.Empty(original.Alerts);
        var updated = input with { Reason = "补码", Relabel = true,
            Lines = [.. input.Lines.Take(3), Scan("BOT-09"), new("uncoded", 1, "瓶")] };
        var corrected = Count(plan, snapshot, updated, original);
        Assert.Equal((10, 9, 1), (corrected.Total, corrected.Coded, corrected.Uncoded));
        Assert.Equal(10, Count(plan, snapshot, updated, corrected).Total);
        Fails("RELABEL_TOTAL", "lines", () => Count(plan, snapshot,
            updated with { Lines = [.. updated.Lines, Batch(1)] }, original));
        Fails("CODE_REMOVAL", "lines", () => Count(plan, snapshot, Report(Batch(10)), corrected));
    }

    [Theory]
    [InlineData("CONFLICT-01", "瓶", "CODE_CONFLICT")]
    [InlineData("BOX-99", "箱", "CODE_RANGE")]
    [InlineData("BOX-01", "瓶", "UNRECOGNIZED")]
    [InlineData("BOT-001", "瓶", "UNRECOGNIZED")]
    [InlineData("BOT-00", "瓶", "UNRECOGNIZED")]
    [InlineData("INVALID-ALIAS", "瓶", "UNRECOGNIZED")]
    public void RejectUnknownConflictingOrOutOfScopeAlias(string alias, string unit, string code)
    {
        var plan = Scope();
        Fails(code, "lines[0].code", () => Count(plan, Frozen(plan), Report(Scan(alias, unit)), null));
    }

    [Fact]
    public void ValidateEachInputBeforeApprovalWithoutEchoingValues()
    {
        var plan = Scope();
        var snapshot = Frozen(plan);
        CountResult Check(ReportInput input) => Count(plan, snapshot, input, null);
        Fails("LINES", "lines", () => Check(Report()));
        Fails("LINES", "lines", () => Check(Report(Enumerable.Repeat(Batch(1), 201).ToArray())));
        Fails("QUANTITY", "lines[0].quantity", () => Check(Report(Batch(0), Batch(1))));
        Fails("QUANTITY", "lines[0].quantity", () => Check(Report(Batch(-1))));
        Fails("QUANTITY", "lines[0].quantity", () => Check(Report(Batch(int.MaxValue))));
        Fails("TOTAL_LIMIT", "lines[1].quantity", () => Check(Report(Batch(1_000_000), Batch(1))));
        Fails("UNIT", "lines[0].unit", () => Check(Report(Batch(1, "件"))));
        Fails("UNEXPECTED_CODE", "lines[0].code", () => Check(Report(Batch(1) with { Code = "BOT-01" })));
        Fails("PHOTO", "photoRef", () => Check(Report(Batch(1)) with { PhotoRef = "TEST-PHOTO-00" }));
        Fails("REASON", "reason", () => Check(Report(Batch(1)) with { Reason = "unapproved" }));
        var bad = Assert.Throws<StockFault>(() => Check(Report(Batch(1)) with { EvidenceRef = "INVALID-ALIAS" }));
        Assert.Equal("EVIDENCE", bad.Code);
        Assert.DoesNotContain("INVALID-ALIAS", bad.Message);
    }

    [Fact]
    public void UnreportedZeroAndMissingEvidenceAreDifferent()
    {
        var plan = Scope("W03");
        var snapshot = Frozen(plan);
        Assert.False(Compare(plan, snapshot, null, true).Eligible);
        var missing = Count(plan, snapshot, Report(Batch(0)) with { EvidenceRef = "", PhotoRef = "TEST-PHOTO-01" }, null);
        Assert.NotEmpty(missing.Alerts);
        Assert.False(Compare(plan, snapshot, missing, true).Eligible);
        var zero = Count(plan, snapshot, Report(Batch(0)), missing);
        Assert.Equal(0, zero.Total);
        Assert.Empty(zero.Alerts);
        Assert.False(Compare(plan, snapshot, zero, false).Eligible);
        Assert.True(Compare(plan, snapshot, zero, true).Eligible);
    }

    [Fact]
    public void DifferenceNeedsEvidenceReasonAndIndependentDecision()
    {
        var plan = Scope();
        var source = Frozen(plan);
        var input = Report(Batch(99));
        var incomplete = Count(plan, source, input with { EvidenceRef = "" }, null);
        Assert.Equal(2, incomplete.Alerts.Length);
        Assert.False(Compare(plan, source, incomplete, true).Eligible);
        var complete = Count(plan, source, input with { Reason = "破损" }, incomplete);
        Assert.Equal(-1, complete.Difference);
        Assert.Empty(complete.Alerts);
        Assert.False(Compare(plan, source, complete, false).Eligible);
        Assert.True(Compare(plan, source, complete, true).Eligible);
        Assert.Equal(100, source.Book);
    }

    [Fact]
    public void RepeatedFirstCountAndPreflightDoNotConsumeAnotherBottle()
    {
        var plan = Scope();
        var source = Frozen(plan);
        var report = Report(Scan("BOX-01", "箱"), Batch(94));
        var count = Count(plan, source, report, null);
        for (int i = 0; i < 3; ++i)
        {
            var next = Count(plan, source, report, count);
            Assert.Equal(count.PhysicalIds, next.PhysicalIds);
            Assert.Equal(100, next.Total);
            Assert.Equal(100, source.Book);
            Assert.Equal(108, source.EtsCodes);
            Assert.Equal(100, source.EtsComparable);
            var check = Compare(plan, source, next, true);
            Assert.True(check.Eligible);
            Assert.Equal(0, check.NandaGap);
            Assert.Equal(0, check.EtsGap);
            Assert.Equal(99, check.AfterCutoff);
        }
    }

    [Theory]
    [InlineData("month")]
    [InlineData("quarter")]
    [InlineData("special")]
    public void RoutineSupplementHasNoOpeningAndNeverOverwritesBook(string cycle)
    {
        var plan = Scope("W02") with { Cycle = cycle };
        var snapshot = Frozen(plan);
        var first = Count(plan, snapshot, Report(Batch(16)) with { Reason = "破损" }, null);
        var latest = Count(plan, snapshot, Report(Batch(15)) with { Reason = "复点" }, first);
        Assert.Equal(16, first.Total);
        Assert.Equal(-1, first.Difference);
        Assert.Equal(15, latest.Total);
        Assert.Equal(-2, latest.Difference);
        Assert.Equal(17, snapshot.Book);
        var check = Compare(plan, snapshot, latest, true);
        Assert.False(check.Eligible);
        Assert.Equal(21, check.AfterCutoff);
        Assert.Contains(check.Errors, text => text.Contains("待交接"));
    }

    [Theory]
    [InlineData("W04", "权威来源")]
    [InlineData("W05", "南大与财务")]
    [InlineData("W06", "未清权益")]
    [InlineData("W07", "归属冲突")]
    [InlineData("W08", "仅有码数")]
    [InlineData("W09", "账面凭据")]
    [InlineData("W10", "南大存量缺失")]
    [InlineData("W11", "截止点")]
    public void AReviewedCountCannotOverrideSourceGaps(string warehouse, string error)
    {
        var plan = Scope(warehouse);
        var source = Frozen(plan);
        var count = Count(plan, source, Report(Batch(100)) with { Reason = "复点" }, null);
        var result = Compare(plan, source, count, true);
        Assert.False(result.Eligible);
        Assert.Contains(result.Errors, text => text.Contains(error));
        if (warehouse is "W08" or "W11") Assert.Null(result.EtsGap);
        if (warehouse is "W04" or "W09" or "W10") Assert.Null(result.NandaGap);
        if (warehouse == "W05")
        {
            Assert.Equal(-4, result.NandaGap);
            Assert.Equal(-2, result.EtsGap);
        }
    }

    [Fact]
    public void MismatchedScopesNeverYieldAGap()
    {
        var plan = Scope();
        var snapshot = Frozen(plan);
        Plan[] changed = [plan with { Bin = "B02" }, plan with { Category = "channel2" },
            plan with { BatchId = "NEW-01" }, plan with { ProductCode = "00018" },
            plan with { Cutoff = "2026-12-21T00:00:00+08:00" }];
        foreach (Plan other in changed)
        {
            Fails("SCOPE_CHANGED", "id", () => Count(other, snapshot, Report(Batch(100)), null));
            var result = Compare(other, snapshot, null, true);
            Assert.False(result.Eligible);
            Assert.Null(result.NandaGap);
            Assert.Null(result.EtsGap);
        }
    }
}
