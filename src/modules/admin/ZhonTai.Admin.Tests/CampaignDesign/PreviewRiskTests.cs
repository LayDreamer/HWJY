using HWJY.Marketing.CampaignDesign.Rules;
using HWJY.Marketing.Contracts;
using Xunit;

namespace ZhonTai.Admin.Tests.CampaignDesign;

[Trait("P0Gate", "Required"), Trait("M02", "Unit")]
public sealed class PreviewRiskTests
{
    static DesignConfig SameDay => DesignRules.Sample() with
    {
        ParticipationLimit = 3, WinLimit = 2, ClaimLimit = 1,
        Start = "2026-12-29 08:00:00", End = "2026-12-29 20:00:00",
        ClaimStart = "2026-12-29 08:00:00", ClaimEnd = "2026-12-29 20:00:00",
        RedeemStart = "2026-12-29 08:00:00"
    };

    [Theory]
    [InlineData("2026-12-29 20:00:00","CLAIM_CAPACITY")]
    [InlineData("2026-12-30 00:00:00","CLAIM_CAPACITY")]
    [InlineData("2026-12-30 00:00:01","CLAIM_CARRY_REVIEW")]
    public void LastInstantAndUnapprovedCarry(string deadline, string code)
    {
        var c = SameDay with { ClaimEnd = deadline };
        var result = DesignRules.Evaluate(c);
        Assert.False(result.Valid);
        Assert.Contains(result.Issues, i => i.Code == code);
        Assert.True(DesignRules.Evaluate(c with { ClaimLimit = 2 }).Valid);
    }

    [Theory]
    [InlineData(1,1,0,1,"CLAIM_CAPACITY")]
    [InlineData(2,2,1,1,"HISTORY_WINS")]
    [InlineData(2,1,1,0,"HISTORY_CLAIMS")]
    [InlineData(3,0,0,0,"HISTORY_USED")]
    [InlineData(1,1,1,1,"HISTORY_UNKNOWN")]
    [InlineData(1,0,1,0,"HISTORY_UNKNOWN")]
    [InlineData(1,2,0,0,"HISTORY_UNKNOWN")]
    public void RevisionCannotIgnoreExistingLiabilities(int used, int won, int claimed, int pending, string code)
    {
        var result = DesignRules.EvaluateHistory(SameDay,new(used,won,claimed,pending),sample:"old");
        Assert.False(result.Valid);
        Assert.Contains(result.Issues, i => i.Code == code);
        Assert.Equal(used,result.Budget.Used);
        Assert.DoesNotContain(result.Groups,g => g.Status == "hit");
    }

    [Fact]
    public void PartialHistoryCannotBeTreatedAsNoWins()
    {
        var c = SameDay with { ClaimLimit = 2 };
        Assert.Contains(DesignRules.Evaluate(c,1).Issues, i => i.Code == "HISTORY_UNKNOWN");
        Assert.True(DesignRules.EvaluateHistory(c,new(1,1,0,1)).Valid);
        Assert.True(DesignRules.EvaluateHistory(SameDay,new(2,0,0,0)).Valid);
    }

    [Fact]
    public void StackedPoolsShareTargetsWithoutInventingItems()
    {
        var c = DesignRules.Sample("combo");
        var group = c.Groups[0] with { Stack = true, StackApproval = "STACK-01" };
        var result = DesignRules.Evaluate(c with {
            Groups = [group, group with { Pool = "extra" }],
            Pools = [c.Pools[0], c.Pools[0] with { Key = "extra" }]
        },sample:"old");
        Assert.True(result.Valid);
        Assert.Equal(2000,result.Budget.PoolSlots);
        Assert.Equal(1000,result.Budget.PrizeSlots);
        Assert.Equal(1000,result.Budget.TheoreticalCount);
        Assert.Null(result.Budget.DistinctItems);
        Assert.Equal(0,result.Budget.GuaranteedCount);
    }
}
