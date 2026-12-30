using System.Text.Json;
using HWJY.Marketing.CodeTrace;
using HWJY.Marketing.Contracts;
using Xunit;

namespace HWJY.Marketing.Tests;

public sealed class ContractTests
{
    [Fact]
    public void BoundInputRetainsOriginalButCannotBeLoggedAsPlainText()
    {
        var sample = Guid.NewGuid().ToString("N");
        var body = JsonSerializer.Serialize(new { ExpectedOrgId = "A", RawCode = sample,
            OccurredAt = "2025-12-31T16:00:00Z", Scene = "M03" });
        var a = JsonSerializer.Deserialize<TraceInput>(body)!;
        var b = JsonSerializer.Deserialize<SceneInput>(body)!;
        Assert.Equal(sample, a.RawCode);
        Assert.Equal(sample, b.RawCode);
        Assert.DoesNotContain(sample, JsonSerializer.Serialize(a) + JsonSerializer.Serialize(b) + a + b);
    }

    [Fact]
    public void EvidenceHandlesAreScopedAndCannotReplayOutsideTheRequestingUser()
    {
        var actor = new Actor(1,"A","73031001");
        using var probes = new Probes(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        var source = new SampleTraceSource();
        var raw = Guid.NewGuid().ToString("N");
        var result = source.Resolve(actor.SubjectId,actor.OrgId,raw,DateTimeOffset.UtcNow.AddDays(-1));
        var returned = probes.Issue(actor,result,raw);
        Assert.NotNull(returned.ProbeId);
        Assert.Empty(returned.SourceKey);
        Assert.Null(probes.Get(actor with { UserId=2 },returned.ProbeId));
        Assert.Null(probes.Get(actor with { OrgId="73031002" },returned.ProbeId));
        Assert.Null(probes.Get(actor with { SubjectId="B" },returned.ProbeId));
        var observed = probes.Get(actor,returned.ProbeId)!;
        Assert.Equal(64, observed.SourceKey.Length);
        Assert.DoesNotContain(raw,JsonSerializer.Serialize(observed));
        Assert.Equal(observed.SourceKey,probes.Get(actor,probes.Issue(actor,result,raw).ProbeId)!.SourceKey);
    }

    [Theory]
    [InlineData("2025-12-31T23:59:59")]
    [InlineData("2025-12-31")]
    [InlineData("2026-02-29T08:00:00Z")]
    public void RejectNonexistentOrUnzonedTime(string invalid)
    {
        var raw = Guid.NewGuid().ToString("N");
        Assert.Equal("CT.Input", Assert.Throws<TraceFault>(()=>TraceOperations.Time(raw,invalid)).Code);
        Assert.Equal(TraceOperations.Time(raw,"2025-12-31T16:00:00Z"),TraceOperations.Time(raw,"2026-01-01T00:00:00+08:00"));
    }
}
