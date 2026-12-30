using System;
using System.Linq;
using System.Text.Json;
using HWJY.Marketing.CampaignDesign.Rules;
using HWJY.Marketing.Contracts;
using Xunit;

namespace ZhonTai.Admin.Tests.CampaignDesign;

[Trait("P0Gate", "Required"), Trait("M02", "Unit")]
public sealed class RulesTests
{
    static DesignConfig Example => DesignRules.Sample();
    static DesignPool Main => Example.Pools[0];
    static DesignGroup First => Example.Groups[0];
    static TrialResult Check(DesignConfig c, string sample = "old") => DesignRules.Evaluate(c, sample: sample);
    static void Error(TrialResult result, string field, string code)
    {
        Assert.False(result.Valid);
        Assert.Contains(result.Issues, issue => issue.Field == field && issue.Code == code);
        Assert.DoesNotContain(result.Groups, g => g.Status == "hit");
    }

    [Theory]
    [InlineData("cash")]
    [InlineData("coupon")]
    [InlineData("bottle")]
    [InlineData("combo")]
    public void TemplatesAreValidAndOperationsPure(string kind)
    {
        var c = DesignRules.Sample(kind);
        var before = JsonSerializer.Serialize(c);
        var first = Check(c);
        Assert.True(first.Valid);
        Assert.Equal("hit", first.Groups[0].Status);
        Assert.Equal("TEST-REF-01", first.Groups[0].EvidenceRef);
        Assert.Equal(JsonSerializer.Serialize(first), JsonSerializer.Serialize(Check(c)));
        Assert.Equal(before, JsonSerializer.Serialize(c));
        Assert.Equal(0, first.Budget.GuaranteedCount);
    }

    [Theory]
    [InlineData("old", "hit")]
    [InlineData("new", "excluded")]
    [InlineData("unknown", "pending")]
    [InlineData("archive", "pending")]
    [InlineData("other", "excluded")]
    [InlineData("begin", "hit")]
    [InlineData("end", "excluded")]
    [InlineData("used", "excluded")]
    public void EvidenceAndTimeBoundaries(string sample, string expected)
    {
        var result = Check(Example, sample);
        Assert.True(result.Valid);
        Assert.Equal(expected, Assert.Single(result.Groups).Status);
        if (sample == "other") Assert.Empty(result.Groups[0].EvidenceRef);
    }

    [Fact]
    public void IncompleteEvidenceNeverEstablishesEligibility()
    {
        var c = Example with { Groups = [First with { RequireSale = true }] };
        Assert.Equal("pending", Check(c).Groups[0].Status);
        Assert.Equal("excluded", Check(Example with { Groups = [First with { Product = "P18" }] }).Groups[0].Status);
        Assert.Equal("excluded", Check(Example with { Channel = "dealer" }).Groups[0].Status);
        Error(Check(c, "unverified"), "sample", "UNKNOWN_SAMPLE");
    }

    [Fact]
    public void DraftSafetyIsSeparateFromReadiness()
    {
        Assert.True(DesignRules.Safe(new()));
        Assert.False(DesignRules.Safe(null));
        Assert.False(DesignRules.Safe(Example with { Groups = [null] }));
        Assert.False(DesignRules.Safe(Example with { Components = ["<script>"] }));
        Assert.False(DesignRules.Safe(Example with { Components = [new string('a', 33)] }));
        Assert.False(DesignRules.Safe(Example with { Pools = [Main with { Prizes = new DesignPrize[33] }] }));
        Assert.False(DesignRules.Safe(Example with { Payer = "select *" }));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DesignConfig>("""{"sql":"x"}"""));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DesignConfig>("""{"Pools":[{"script":"x"}]}"""));
        Error(Check(Example with { Components = ["cash", "poster", "unknown"] }), "components[2]", "UNSUPPORTED_COMPONENT");
        Error(Check(Example with { Components = ["cash", "poster", "card"] }), "components[2]", "UNSUPPORTED_COMPONENT");
        Error(Check(Example with { Material = "" }), "material", "MISSING_MATERIAL");
        Error(Check(Example with { MaterialUntil = "2025-01-01 00:00:00" }), "materialUntil", "MATERIAL_EXPIRED");
        Error(Check(Example with { End = Example.Start }), "end", "INVALID_WINDOW");
        Error(Check(DesignRules.Sample("coupon") with { RedeemEnd = "" }), "redeemEnd", "TIME_REQUIRED");
        Error(Check(DesignRules.Sample("bottle") with { AllowReuse = true }), "allowReuse", "NO_COUPON");
    }

    [Fact]
    public void CopyClearsContextAndRevisionRetainsUsage()
    {
        var original = Example with { Groups = [First with { Stack = true, StackApproval = "STACK-01" }] };
        var copy = DesignRules.Copy(original);
        Assert.Equal(original.Material, copy.Material);
        Assert.Equal(original.Groups[0].Product, copy.Groups[0].Product);
        Assert.Equal(original.Pools[0].Prizes[0], copy.Pools[0].Prizes[0]);
        Assert.Empty(copy.Start);
        Assert.Empty(copy.RedeemStore);
        Assert.Empty(copy.Authorization);
        Assert.Empty(copy.Account);
        Assert.Empty(copy.Groups[0].Roster);
        Assert.Empty(copy.Groups[0].StackApproval);
        Assert.Equal(0, copy.AvailableCents);
        Assert.Equal(0, copy.RequestedCents);
        Error(Check(copy), "groups[0].region", "REGION_REQUIRED");
        Error(Check(original with { Groups = [First with { Region = "B" }] }), "groups[0].roster", "ROSTER_REQUIRED");
        Error(DesignRules.Evaluate(original, 1, sample: "old"), "participationLimit", "HISTORY_USED");
        Error(DesignRules.Evaluate(original with { Material = "harvest" }, 1), "participationLimit", "HISTORY_USED");
        Error(DesignRules.Evaluate(original, templateEnabled: false), "template", "TEMPLATE_DISABLED");
    }

    [Fact]
    public void ResolveConflictOnlyByExplicitGrantOrPriority()
    {
        var c = Example with { Components = ["poster", "cash", "combo"], Groups = [First, First] };
        Error(Check(c), "groups[1].priority", "PRIORITY_CONFLICT");
        var priority = Check(c with { Groups = [First, First with { Priority = 11 }] });
        Assert.True(priority.Valid);
        Assert.Equal("hit", priority.Groups[0].Status);
        Assert.Equal("excluded", priority.Groups[1].Status);
        Assert.Equal(Example.Pools[0].Prizes[0].PriceCents * 500, priority.Budget.PrizeCents);
        var pending = Check(c with { Groups = [First with { RequireSale = true }, First with { Priority = 11 }] });
        Assert.All(pending.Groups, g => Assert.Equal("pending", g.Status));
        var stack = First with { Stack = true, StackApproval = "STACK-01" };
        var second = stack with { Pool = "extra" };
        var combination = c with { Groups = [stack, second], Pools = [Main, Main with { Key = "extra" }] };
        Assert.True(Check(combination).Valid);
        Assert.All(Check(combination).Groups, g => Assert.Equal("hit", g.Status));
        Error(Check(combination with { Groups = [stack, second with { StackApproval = "" }] }),
            "groups[1].stackApproval", "STACK_NOT_AUTHORIZED");
        Error(Check(c with { Groups = [stack, stack] }), "groups[1].pool", "DUPLICATE_POOL");
    }

    [Fact]
    public void BalanceRecheckPreservesApplicationButChangeInvalidatesEvidence()
    {
        var c = Example with { AvailableCents = 1499900 };
        var shortfall = Check(c);
        Error(shortfall, "availableCents", "INSUFFICIENT_FUNDS");
        Assert.Equal(100, shortfall.Budget.GapCents);
        Assert.Equal(1500000, shortfall.Budget.RequestedCents);
        var topped = c with { AvailableCents = 1600000 };
        Assert.True(Check(topped).Valid);
        Assert.Equal(DesignRules.Responsibility(c), DesignRules.Responsibility(topped));
        Assert.Equal(DesignRules.Responsibility(c), DesignRules.Responsibility(c with { Material = "harvest" }));
        var revised = topped with { RequestedCents = 1600000 };
        Assert.NotEqual(DesignRules.Responsibility(c), DesignRules.Responsibility(revised));
        Error(Check(revised), "authorization", "REAPPLY");
        Assert.True(Check(revised with { Authorization = "TEST-16000" }).Valid);
        Error(Check(topped with { Merchant = "merchant-b" }), "authorization", "REAPPLY");
        Error(Check(topped with { Account = "fund-b" }), "authorization", "REAPPLY");
        Error(Check(topped with { Payer = "org-b" }), "authorization", "REAPPLY");
    }

    [Fact]
    public void ProbabilityDoesNotReplaceTheHardCap()
    {
        var p = Main with { Mode = "probability", MissCount = 0, MissValue = 9900,
            Prizes = [new("cash", 500, 1000, 100)] };
        var result = Check(Example with { Pools = [p] });
        Assert.True(result.Valid);
        Assert.Equal(110000, result.Budget.ExpectedCents);
        Assert.Equal(600000, result.Budget.TotalCents);
        Error(Check(Example with { Pools = [p with { MissValue = 9800 }] }), "pools[0].missValue", "PROBABILITY_SUM");
        Error(Check(Example with { Pools = [Main with { MissValue = 499 }] }), "pools[0].prizes", "WEIGHT_RATIO");
        Error(Check(Example with { Pools = [Main with { MissCount = 499 }] }), "pools[0].missCount", "SLOT_SUM");
        Error(Check(Example with { Pools = [Main with { Prizes = [new("cash", 500, 0, 500)] }] }),
            "pools[0].prizes[0].priceCents", "BAD_PRICE");
        Error(Check(Example with { FeeBps = 10001 }), "feeBps", "BAD_RATE");
        Error(Check(Example with { TargetCount = int.MaxValue, ChannelCents = int.MaxValue }), "pools", "OUT_OF_RANGE");
    }

    [Fact]
    public void NullNestedValuesCannotReachCalculation()
    {
        DesignConfig[] invalid =
        [
            Example with { Components = [null] },
            Example with { Pools = null },
            Example with { Pools = [null] },
            Example with { Pools = [Main with { Prizes = null }] },
            Example with { Pools = [Main with { Prizes = [null] }] },
            Example with { Groups = null },
            Example with { Groups = [First with { Product = null }] },
            Example with { End = null },
            Example with { Material = null },
            Example with { Authorization = null }
        ];
        foreach (var c in invalid) Error(Check(c), "config", "UNSAFE_CONFIG");
    }

    [Fact]
    public void IntBoundsCannotWrapIntoAnAuthorizableBudget()
    {
        int[] extremes = [int.MinValue, -1, 0, 1, int.MaxValue];
        foreach (var signed in extremes)
        foreach (var capacity in extremes)
        {
            var prize = new DesignPrize("cash", capacity, signed, signed);
            var p = Main with { Rounds = capacity, Slots = capacity, MissCount = signed, MissValue = signed,
                Prizes = Enumerable.Repeat(prize, 32).ToArray() };
            var c = Example with { Pools = [p], UnitCents = signed, FeeBps = signed, TargetCount = capacity,
                RequestedCents = capacity, AvailableCents = signed, ChannelCents = signed };
            var trial = Check(c);
            Assert.False(trial.Valid);
            Assert.True(trial.Budget.TotalCents >= 0);
            Assert.True(trial.Budget.GapCents >= 0);
        }
        var oversized = new DesignPrize("cash", 1000000, int.MaxValue, int.MaxValue);
        var huge = Main with { Slots = 1000000, Mode = "probability", Rounds = 1,
            Prizes = Enumerable.Repeat(oversized, 32).ToArray() };
        Error(Check(Example with { Pools = [huge] }), "pools", "OUT_OF_RANGE");
    }

    [Fact]
    public void FractionalPolicyIsRoundedDownAndProjectionUp()
    {
        var p = Main with { Slots = 1, Mode = "probability", MissCount = 0, MissValue = 9999,
            Prizes = [new("cash", 1, 1, 1)] };
        var c = Example with { TargetCount = 1, UnitCents = 19999, ChannelCents = 0, FeeBps = 1, Pools = [p] };
        var result = Check(c);
        Assert.True(result.Valid);
        Assert.Equal(1, result.Budget.PolicyCents);
        Assert.Equal(1, result.Budget.ExpectedCents);
        Assert.Equal(0, result.Budget.RemainingCents);
    }

    [Fact]
    public void ReviewExampleASeparateFundingAndEarlyClosure()
    {
        var p = Main with { Rounds = 50, Prizes = [new("cash", 5, 8800, 5), new("cash", 20, 1880, 20),
            new("cash", 100, 500, 100), new("cash", 375, 100, 375)] };
        var c = Example with { Pools = [p], TargetCount = 50000, RequestedCents = 15000000,
            AvailableCents = 15000000, FeeBps = 0, Authorization = "" };
        var result = Check(c);
        // This review-only calculation is NOT a local approval for 150,000 yuan.
        Error(result, "authorization", "REAPPLY");
        Assert.Equal(8455000, result.Budget.PrizeCents);
        Assert.Equal(13455000, result.Budget.TotalCents);
        Assert.Equal(1545000, result.Budget.RemainingCents);
        Assert.Equal(50000, result.Budget.TheoreticalCount);
        var closed = p with { SealedSlots = 80 };
        Assert.Equal(920, Check(c with { Pools = [closed] }).Budget.TheoreticalCount);
        Assert.Equal(49920, Check(c with { Pools = [closed with { ContinueOnExhaust = true }] }).Budget.TheoreticalCount);
    }

    [Fact]
    public void ReviewExampleCPolicyAndTargetCharges()
    {
        var p = Main with { MissCount = 690, MissValue = 690, Prizes =
            [new("cash", 10, 8500, 10), new("cash", 100, 2000, 100), new("cash", 200, 500, 200)] };
        var c = Example with { Pools = [p], FeeBps = 500 };
        var trial = Check(c);
        Assert.True(trial.Valid);
        Assert.Equal(485000, trial.Budget.TotalCents);
        Assert.Equal(15000, trial.Budget.RemainingCents);
        var increased = Check(c with { Pools = [p with { Prizes = [p.Prizes[0] with { PriceCents = 10500 },
            p.Prizes[1], p.Prizes[2]] }] });
        Error(increased, "feeBps", "POLICY_EXCEEDED");
        Assert.Equal(-5000, increased.Budget.RemainingCents);
        Assert.Equal(5000, increased.Budget.PolicyGapCents);
    }
}

