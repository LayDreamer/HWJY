using HWJY.Data.Contracts;
using HWJY.Marketing.Contracts;
using HWJY.Marketing.Stocktake;
using Xunit;

namespace HWJY.Marketing.Tests;

public sealed class JointReviewTests
{
    private const string At = "2026-10-31T23:59:59+08:00";
    private const string Seen = "2026-11-01T00:00:00.0000000Z";
    private const string Org = "850802000000000001";

    private static Sheet TaskFor(string batch)
    {
        int coded = batch == "NEW-01" ? 24 : 12;
        return new Sheet
        {
            Id = 55, Owner = 77, Revision = 3, Status = "checked", Finance = 900, Reporter = 901,
            Plan = new("first", "channel1", "2026-10", "V1", "W01", "B01", "00017", batch, At, "TEST-REF-01"),
            Snapshot = new($"LAB-{Org}-51001", "EAS", "EAS-2026-10-V1", "TEST-REF-01", "41001",
                "101", coded == 12 ? "A04-OLD-6" : "SYN-U02", "瓶", 100, 100, 108, 100, 0, 1,
                true, true, [], "SYN-A", coded == 12 ? "LINE-61" : "LINE-62", "scope",
                coded == 12 ? "2026-10-01T00:00:00Z" : "2026-07-01T00:00:00Z",
                coded == 12 ? "2026-11-01T00:00:00Z" : "2027-01-01T00:00:00Z", "R2", "Verified"),
            Count = new(100, coded, 100-coded, 0, 0,
                Enumerable.Range(1,coded).Select(i => $"41001:{batch}:{i:D3}").ToArray(), [])
        };
    }

    private sealed class Sources(string fault = "") : ICodeTrace, IUnitReviewLookup
    {
        public int Reads { get; private set; }
        public Task<ReviewRow> LookupAsync(ReviewLookup input)
        {
            Reads++;
            if (fault == "revoke-unit" && Reads > 1) throw Access.Denied();
            Assert.Null(input.Version);
            Assert.Equal("00017", input.ProductCode);
            Assert.Equal("2.0000", input.Quantity);
            bool old = input.BatchId == "OLD-01";
            var row = new ReviewRow("9", "401", "189097691009093", "SYN-A", "SYN-CO-01",
                old ? "LINE-61" : "LINE-62", "00017", "样例酒", "500 mL", input.BatchId, At, Seen,
                "2.0", "箱", "Sale", "TEST-REF-01", "I01-PUB-01", "GOODS-17", null, "41001",
                "101", old ? "A04-OLD-6" : "SYN-U02", old ? "12.0000" : "24", "瓶", null, old ? "6" : "12",
                old ? "2026-10-01T00:00:00Z" : "2026-07-01T00:00:00Z",
                old ? "2026-11-01T00:00:00Z" : "2027-01-01T00:00:00Z",
                old ? "SYN-BASIS-A04-OLD-6" : "SYN-BASIS-SYN-U02",
                "Awaiting", 1, false, null, null, false, false, null, null);
            return Task.FromResult(fault switch
            {
                "revision" when Reads == 2 => row with { Version = 2 },
                "mapping" => row with { MappingVersion = "102" },
                "unit" => row with { UnitRuleVersion = "SYN-U01" },
                "source" => row with { SourceInstance = "SYN-B" },
                "publish" => row with { SourceVersion = "I01-PUB-02" },
                "line" => row with { SourceKey = "LINE-64" },
                "raw" => row with { ProductCode = "17" },
                "org" => row with { OrgId = "726122904000002" },
                "subject" => row with { SubjectId = "402" },
                "adopt" => row with { Adoption = "Yes" },
                "unknown" => row with { Status = "Pending", StandardQuantity = null },
                "quantity" => row with { StandardQuantity = "24" },
                "precision" => row with { Quantity = "2.00000" },
                "expiry" => row with { ValidUntil = At },
                _ => row
            });
        }

        public Task<Identification> IdentifyAsync(SceneInput input)
        {
            if (fault == "revoke-code") throw Access.Denied();
            if (fault == "transport") throw new HttpRequestException();
            if (fault == "timeout") return new TaskCompletionSource<Identification>().Task;
            Assert.Equal("M08", input.Scene);
            Assert.Equal("73031001", input.ExpectedOrgId);
            Assert.StartsWith("00I01-",input.RawCode);
            var id = input.RawCode[2..];
            var batch = id.Substring(4,6);
            bool box = id.Contains("BOX",StringComparison.Ordinal);
            int index = int.Parse(id[^2..]);
            int root = box ? index : (index-1)/(batch == "OLD-01" ? 6 : 12) + 1;
            var result = new Identification(id, box ? id : $"41001:{batch}:{index:D3}",
                $"I01-{batch}-BOX-{root:D2}", "41001", batch, "R2", Seen, "Identified", "",
                "TEST-REF-01", "SYN-A", "2026-10-31T15:59:59Z", box ? "箱" : "瓶", "101");
            return Task.FromResult(fault switch
            {
                "restricted" => result with { Status = "Restricted" },
                "physical" when !box => result with { PhysicalItemId = "41001:OLD-01:001" },
                "root" => result with { RootCodeId = "other" },
                "relation" => result with { RelationVersion = "R3" },
                "observed" => result with { ObservedAt = At },
                "batch" => result with { BatchId = "NEW-01" },
                "evidence" => result with { EvidenceRef = "TEST-REF-02" },
                _ => result
            });
        }
    }

    [Theory]
    [InlineData("OLD-01",16)]
    [InlineData("NEW-01",28)]
    public async Task CurrentLineReadTwiceAndEachBoxAndMemberIdentified(string batch, int calls)
    {
        var task = TaskFor(batch);
        var sources = new Sources();
        var proof = await JointReview.VerifyAsync(task,sources,sources,CancellationToken.None);
        Assert.True(JointReview.Required(task));
        Assert.Equal(calls,proof.Calls);
        Assert.Equal(2,sources.Reads);
        JointReview.RequireMatch(proof,task);
        task.Revision++;
        Assert.Throws<StockFault>(() => JointReview.RequireMatch(proof,task));
        task.Revision--;
        task.Count = task.Count! with { Total = 101 };
        Assert.Throws<StockFault>(() => JointReview.RequireMatch(proof,task));
    }

    [Theory]
    [InlineData("revoke-unit","Scope")]
    [InlineData("revoke-code","Scope")]
    [InlineData("transport","Upstream")]
    [InlineData("timeout","Upstream")]
    [InlineData("revision")]
    [InlineData("mapping")]
    [InlineData("unit")]
    [InlineData("source")]
    [InlineData("publish")]
    [InlineData("line")]
    [InlineData("raw")]
    [InlineData("org")]
    [InlineData("subject")]
    [InlineData("adopt")]
    [InlineData("unknown")]
    [InlineData("quantity")]
    [InlineData("precision")]
    [InlineData("expiry")]
    [InlineData("restricted")]
    [InlineData("physical")]
    [InlineData("root")]
    [InlineData("relation")]
    [InlineData("observed")]
    [InlineData("batch")]
    [InlineData("evidence")]
    public async Task NoProofForFailedOrChangedObservation(string fault, string expected = "Authority")
    {
        var task = TaskFor("OLD-01");
        var sources = new Sources(fault);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(fault=="timeout" ? 0.1 : 10));
        var rejection = await Assert.ThrowsAsync<StockFault>(() => JointReview.VerifyAsync(task,sources,sources,stop.Token));
        Assert.Equal(expected,rejection.Code);
        Assert.Throws<StockFault>(() => JointReview.RequireMatch(null,task));
        Assert.Equal("checked",task.Status);
        Assert.Null(task.Approved);
        Assert.Equal(3,task.Revision);
    }
}
