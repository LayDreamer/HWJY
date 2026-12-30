#nullable enable
using HWJY.Marketing.Stocktake;
using System.Text.Json;
using Xunit;

namespace ZhonTai.Admin.Tests.Stocktake;

[Trait("P0Gate", "Required"), Trait("Stocktake", "Domain")]
public sealed class CorrectionTests
{
    [Theory]
    [InlineData("")]
    [InlineData("其他待核")]
    public void ReturningToBookDoesNotEraseCorrectionOnAnotherSubmission(string reason)
    {
        var plan = new Plan("first", "finished", "2026-12", "V1", "W01", "B01",
            "00017", "OLD-01", "2026-12-20T23:59:59+08:00", "TEST-REF-01");
        var snapshot = StockRules.Freeze(plan, "101", "201");
        Assert.Equal(100, snapshot.Book);
        ReportInput Submission(int version, int amount, string why) =>
            new("201", "30", version, [new("batch", amount, "瓶")], "TEST-REF-01", why);
        CountResult Submit(ReportInput input, CountResult? previous) =>
            StockRules.Count(plan, snapshot, input,
                JsonSerializer.Deserialize<CountResult>(JsonSerializer.Serialize(previous)));

        var original = Submit(Submission(1, 99, "复点"), null);
        Assert.Empty(original.Alerts);
        var returned = Submit(Submission(2, 100, reason), original);
        Assert.NotEmpty(returned.Alerts);
        var retry = Submit(Submission(3, 100, ""), returned);
        Assert.Contains("待补差异或补正原因", retry.Alerts);
        Assert.False(StockRules.Compare(plan, snapshot, retry, true).Eligible);
        var corrected = Submit(Submission(4, 100, "复点"), retry);
        Assert.Empty(corrected.Alerts);
        Assert.Equal(0, corrected.Difference);
        Assert.Equal(99, original.Total);
        Assert.NotEmpty(returned.Alerts);
    }

    [Theory]
    [InlineData("OLD-01", "BOX-17")]
    [InlineData("NEW-01", "BOX-09")]
    public void IncompleteMembershipCannotBeFilledUsingTheUnitFactor(string batch, string alias)
    {
        var plan = new Plan("first", "finished", "2026-12", "V1", "W01", "B01",
            "00017", batch, "2026-12-20T23:59:59+08:00", "TEST-REF-01");
        var snapshot = StockRules.Freeze(plan, "101", "201");
        var input = new ReportInput("201", "30", 1, [new("code", 1, "箱", alias)], "TEST-REF-01", "");
        var fault = Assert.Throws<StockFault>(() => StockRules.Count(plan, snapshot, input, null));
        Assert.Equal("PACKING_PENDING", fault.Code);
    }
}
