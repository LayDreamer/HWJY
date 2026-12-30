using HWJY.Marketing.CodeTrace;
using HWJY.Marketing.Contracts;
using Xunit;

namespace HWJY.Marketing.Tests;

public sealed class CaseTests
{
    private static readonly DateTimeOffset At = new(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
    private const string Org = "73031001";
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => At.AddDays(4);
    }

    private readonly SampleTraceSource source = new(new CodeSnapshot(SamplePublication.Build()), new Clock());
    private readonly CaseIdentity item;
    private readonly List<CaseStep> history;
    private CaseEntry Last => history[^1].Entry;

    public CaseTests()
    {
        var probe = source.Recheck("A", Org, "A-Fix", At);
        item = new(50, probe.CodeId, probe.PhysicalItemId, probe.SourceInstance, probe.Status, probe.Reason, At);
        history = [new(1, CaseFlow.Open(probe, At))];
    }

    private TraceResult Adopted(string id, DateTimeOffset at) => source.Adopted("A", Org, id, at);

    private CaseEntry Act(long actor, string action, string? evidence = null, string? decision = null, string? version = null,
        Func<string, DateTimeOffset, TraceResult>? upstream = null)
    {
        var input = new CaseCommand(Org, action, "50", ExpectedVersion: version ?? Last.Version, EvidenceRef: evidence, Decision: decision);
        CaseFlow.Validate(input);
        var entry = CaseFlow.Next(item, history, actor, input, At.AddMinutes(history.Count), upstream ?? Adopted);
        if (int.Parse(entry.Version) > history.Count) history.Add(new(actor, entry));
        return entry;
    }

    private void Propose()
    {
        Act(1, "supplement", "TEST-REF-11");
        Act(1, "submit", decision: "Propose");
        Act(3, "review");
    }

    private void Close()
    {
        Propose();
        Act(1, "adopt", "TEST-ADOPT-01");
        Act(1, "recheck");
    }

    private static void Fault(string code, Action run) => Assert.Equal("CT." + code, Assert.Throws<TraceFault>(run).Code);

    [Fact]
    public void TwoSupplementsReturnAndIndependentReviewPreserveEachReceipt()
    {
        var evidence = Act(1, "supplement", "TEST-REF-11");
        Act(1, "submit", decision: "Propose");
        Act(3, "return");
        Assert.Equal("PendingEvidence", Last.State);
        Act(2, "supplement", "TEST-REF-12");
        Act(1, "submit", decision: "Propose");
        Fault("SelfReview", () => Act(1, "review"));
        Fault("SelfReview", () => Act(2, "return"));
        Assert.Empty(CaseFlow.Detail(item, history, 2).Row.Actions);
        Act(3, "review");
        Assert.Equal("AwaitingAdoption", Last.State);
        Assert.Equal("Proposed", Last.MappingStatus);
        Assert.Equal(evidence, Act(1, "supplement", "TEST-REF-11", version: "1"));
        Assert.Equal(7, history.Count);
        var entries = CaseFlow.Detail(item, history, 3).Entries;
        Assert.Equal(3, entries.Select(x => x.ActorLabel).Distinct().Count());
        Assert.Equal(7, entries.Select(x => x.ReceiptId).Distinct().Count());
        Assert.Equal(["TEST-REF-11", "TEST-REF-12"], entries.Where(x => x.Action == "supplement").Select(x => x.EvidenceRef));
    }

    [Fact]
    public void MappingRecheckAndOriginalCorrectionAreThreeIndependentFacts()
    {
        Propose();
        var before = Last;
        Fault("State", () => Act(1, "correct", "TEST-CORRECT-01"));
        var applied = Act(1, "adopt", "TEST-ADOPT-01");
        Assert.Equal(("Adopted", "Pending", "Unchanged"), (applied.MappingStatus, applied.RecheckStatus, applied.CorrectionStatus));
        Assert.NotEqual(before.MappingVersion, applied.MappingVersion);
        Assert.Equal("A-P17", applied.ProductId);
        Assert.Empty(before.ProductId);
        var failed = Act(1, "recheck", upstream: (id, at) => Adopted(id, at) with { Status = "Overlap" });
        Assert.Equal(("PendingRecheck", "Failed"), (failed.State, failed.RecheckStatus));
        Assert.Empty(failed.EvidenceRef);
        Fault("State", () => Act(1, "correct", "TEST-CORRECT-01"));
        var passed = Act(1, "recheck");
        Assert.Equal(("Closed", "Passed", "Unchanged"), (passed.State, passed.RecheckStatus, passed.CorrectionStatus));
        Fault("Pending", () => Act(1, "correct", "TEST-CORRECT-01", upstream: (id, at) => Adopted(id, at) with { ProductId = "different" }));
        var corrected = Act(1, "correct", "TEST-CORRECT-01");
        Assert.Equal("Corrected", corrected.CorrectionStatus);
        Fault("State", () => Act(1, "correct", "TEST-CORRECT-01"));
    }

    [Fact]
    public void AppealNeedsFreshEvidenceAndRetainsPriorConclusionUntilAdjudication()
    {
        Close();
        var closed = Last;
        Fault("Duplicate", () => Act(1, "appeal", "TEST-REF-11"));
        var appeal = Act(2, "appeal", "TEST-REF-19");
        Assert.NotEmpty(appeal.AppealId);
        Assert.Equal(closed.Conclusion, appeal.Conclusion);
        Assert.Equal(appeal, Act(2, "appeal", "TEST-REF-19"));
        Act(1, "submit", decision: "Restrict");
        Assert.Equal("Propose", Last.Conclusion);
        Fault("SelfReview", () => Act(1, "review"));
        Fault("SelfReview", () => Act(2, "review"));
        Act(3, "review");
        Assert.Equal(("Closed", "Restrict", appeal.AppealId), (Last.State, Last.Conclusion, Last.AppealId));
        Assert.Equal("Propose", closed.Conclusion);
        Assert.Equal("Adopted", Last.MappingStatus);
        Assert.Equal("NotStarted", Last.RecheckStatus);
        Assert.Single(history, x => x.Entry.Action == "appeal");
        Assert.DoesNotContain("correct", CaseFlow.Detail(item, history, 3).Row.Actions);
    }

    [Fact]
    public void DeniedOrSupersededSourceCannotBeAdopted()
    {
        Propose();
        Fault("Pending", () => Act(1, "adopt", "TEST-ADOPT-01", upstream: (id, at) => source.Adopted("B", "73031002", "B-Fix", at)));
        Fault("Pending", () => Act(1, "adopt", "TEST-ADOPT-01", upstream: (id, at) => Adopted(id, at) with { MappingVersion = "M0" }));
        Assert.Equal("AwaitingAdoption", Last.State);
        Act(3, "return");
        Assert.Equal("PendingEvidence", Last.State);
        Act(1, "supplement", "TEST-REF-12");
        Act(1, "submit", decision: "Restrict");
        Act(3, "review");
        Assert.Equal("Unchanged", Last.MappingStatus);
    }

    [Fact]
    public void StaleVersionAndCrossActorReplayCannotAppend()
    {
        Act(1, "supplement", "TEST-REF-11");
        Fault("Stale", () => Act(2, "supplement", "TEST-REF-12", version: "1"));
        Fault("Duplicate", () => Act(2, "supplement", "TEST-REF-11"));
        Assert.Equal(2, history.Count);
    }

    [Theory]
    [InlineData("supplement", "")]
    [InlineData("supplement", "TEST-REF-A")]
    [InlineData("supplement", "TEST-REF-01\n")]
    [InlineData("appeal", "https://example.invalid")]
    [InlineData("adopt", "TEST-REF-01")]
    [InlineData("correct", "TEST-ADOPT-01")]
    [InlineData("review", "TEST-REF-03")]
    public void RejectUnstructuredOrWrongKindEvidence(string action, string reference) =>
        Fault("Evidence", () => Act(1, action, reference));

    [Fact]
    public void UnknownProbeNeedsServerFingerprintAndKnownAliasesConverge()
    {
        var cap = source.Recheck("A", Org, "A-Cap", At);
        var bottle = source.Recheck("A", Org, "A-Bottle", At);
        var sibling = source.Recheck("A", Org, "A-Bottle2", At);
        string Key(TraceResult result) => CaseFlow.BusinessKey(result.PhysicalItemId, result.CodeId);
        Assert.Equal(Key(cap), Key(bottle));
        Assert.NotEqual(Key(cap), Key(sibling));
        Assert.NotEqual(CaseFlow.BusinessKey("", "", "fingerprint-a"), CaseFlow.BusinessKey("", "", "fingerprint-b"));
        Fault("Probe", () => CaseFlow.BusinessKey("", ""));
    }
}
