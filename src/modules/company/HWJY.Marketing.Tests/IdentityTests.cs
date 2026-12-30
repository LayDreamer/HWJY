using System.Text.Json;
using HWJY.Marketing.CodeTrace;
using HWJY.Marketing.Contracts;
using Xunit;

namespace HWJY.Marketing.Tests;

public sealed class IdentityTests
{
    private const string A = "73031001", B = "73031002";
    private static readonly DateTimeOffset BusinessTime = new(2025, 6, 1, 4, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Changed = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Changed.AddMonths(8);
    }
    private readonly PublishedCodes _feed = SamplePublication.Build();
    private readonly SampleTraceSource _source = new(new CodeSnapshot(SamplePublication.Build()), new Clock());
    private static string Original(string label) => string.Concat("00", label, "-17");
    private TraceResult Lookup(string label) => _source.Resolve("A", A, Original(label), BusinessTime);

    [Theory]
    [InlineData("Cap", "盖")]
    [InlineData("Bottle", "瓶")]
    [InlineData("Box", "盒")]
    [InlineData("CaseA", "箱")]
    [InlineData("Nanda", "历史活动码")]
    public void IdentifiesOnlyPublishedFactsWithoutReturningOriginal(string label, string kind)
    {
        var result = Lookup(label);
        Assert.Equal("Identified", result.Status);
        Assert.Equal(kind, result.CodeType);
        Assert.Equal("A-" + label, result.CodeId);
        Assert.Equal(label == "Nanda" ? "NANDA-A" : "ETS-A", result.SourceInstance);
        Assert.Equal("00017", result.ProductCode);
        Assert.Equal("OLD-01", result.BatchId);
        Assert.Equal("A-P17", result.ProductId);
        Assert.NotEmpty(result.SourceKey);
        Assert.NotEmpty(result.EvidenceRef);
        Assert.Equal("R1", result.RelationVersion);
        Assert.Equal("R2", result.Current.RelationVersion);
        Assert.All(_feed.Facts, c => Assert.DoesNotContain(c.Original, JsonSerializer.Serialize(result)));
        if (label == "Nanda")
        {
            Assert.NotEmpty(result.ActivityRef);
            Assert.Contains("待核", result.ActivityStatus);
            Assert.Equal("A-LegacyCase", result.RootCodeId);
        }
    }

    [Fact]
    public void SamePhysicalBottleAcrossAliasesButNeverAcrossOtherBottles()
    {
        var cap = Lookup("Cap");
        var bottle = Lookup("Bottle");
        var other = Lookup("Bottle2");
        Assert.NotEqual(cap.CodeId, bottle.CodeId);
        Assert.Equal(cap.PhysicalItemId, bottle.PhysicalItemId);
        Assert.Equal("TEST-REF-01", cap.EvidenceRef);
        Assert.Equal(cap.RootCodeId, other.RootCodeId);
        Assert.NotEqual(cap.PhysicalItemId, other.PhysicalItemId);
        Assert.Equal("NEW-01", Lookup("New").BatchId);
        Assert.Equal("NO-RULE", Lookup("Variant").BatchId);
        Assert.NotEqual(bottle.ProductId, Lookup("Variant").ProductId);
    }

    [Fact]
    public void ScopeIsAJoinedSubjectOrganizationPairAndImmutableAcrossRechecks()
    {
        var a = Lookup("Cap");
        var b = _source.Resolve("B", B, Original("Cap"), BusinessTime);
        Assert.Equal(a.ProductCode, b.ProductCode);
        Assert.NotEqual(a.CodeId, b.CodeId);
        Assert.NotEqual(a.ProductId, b.ProductId);
        Assert.Equal("Unknown", _source.Resolve("A", B, Original("Cap"), BusinessTime).Status);
        Assert.Equal("Unknown", _source.Resolve("", "", Original("Cap"), BusinessTime).Status);
        Assert.Equal("Unknown", _source.Recheck("A", A, b.CodeId, BusinessTime).Status);
        Assert.Equal("Unknown", _source.Adopted("B", B, "A-Fix", BusinessTime).Status);
        Assert.DoesNotContain("B-OtherPack", JsonSerializer.Serialize(Lookup("Cross")));
    }

    [Fact]
    public void HashIsOnlyAnIndexAndExactComparisonDoesNotNormalizeText()
    {
        var collision = new SampleTraceSource(new CodeSnapshot(_feed, _ => "same"), new Clock());
        var raw = Original("Cap");
        Assert.Equal("A-Cap", collision.Resolve("A", A, raw, BusinessTime).CodeId);
        foreach (var value in new[] { raw[1..], raw.ToLowerInvariant(), " " + raw, raw + " ", raw + "\n", "" })
            Assert.Equal("Unknown", collision.Resolve("A", A, value, BusinessTime).Status);
    }

    [Theory]
    [InlineData("Twin", "两源")]
    [InlineData("Double", "域内")]
    public void AmbiguityNeverSelectsAnAuthorityOrReleasesCandidates(string label, string hint)
    {
        var result = Lookup(label);
        Assert.Equal("Ambiguous", result.Status);
        Assert.Contains(hint, result.Reason);
        Assert.Empty(result.CodeId);
        Assert.Empty(result.SourceInstance);
        Assert.Empty(result.Historical.Nodes);
        Assert.Empty(result.Current.Edges);
        Assert.Equal("Ambiguous", _source.Recheck("A", A, "A-TwinETS", BusinessTime).Status);
    }

    [Fact]
    public void RepackUsesHalfOpenUtcPeriodsAndShowsRevokedEdgesOnlyAsEvidence()
    {
        var raw = Original("Bottle");
        var before = _source.Resolve("A", A, raw, Changed.AddTicks(-1));
        var after = _source.Resolve("A", A, raw, Changed.ToOffset(TimeSpan.FromHours(8)));
        Assert.Equal("A-CaseA", before.RootCodeId);
        Assert.Equal("A-CaseB", after.RootCodeId);
        Assert.Equal(after.RootCodeId, before.Current.RootCodeId);
        Assert.Equal("R2", after.RelationVersion);
        Assert.Contains(before.Historical.Edges, e => e.Status == "Revoked");
        Assert.Contains(before.Current.Edges, e => e.Status == "Removed" && e.ParentCodeId == before.RootCodeId);
        Assert.Single(before.Current.Edges, e => e.ChildCodeId == "A-Box" && e.Status == "Active");
        Assert.Equal(before.RootCodeId, Lookup("Bottle").Historical.RootCodeId);
        Assert.Equal("Stale", _source.Resolve("A", A, raw, Changed.AddYears(-2)).Status);
        Assert.Equal("Stale", _source.Resolve("A", A, raw, Changed.AddYears(1)).Status);
    }

    [Theory]
    [InlineData("Loop", "Cycle")]
    [InlineData("Break", "Broken")]
    [InlineData("Cross", "CrossSubject")]
    [InlineData("Overlap", "Overlap")]
    [InlineData("Stale", "Stale")]
    [InlineData("Frozen", "Restricted")]
    [InlineData("Fix", "MissingMapping")]
    public void InvalidLinksOrCurrentRestrictionsCannotBeOverriddenByHistoricalTime(string label, string status)
    {
        var original = Lookup(label);
        Assert.Equal(status, original.Status);
        Assert.NotEmpty(original.Reason);
        Assert.Equal(status, _source.Recheck("A", A, original.CodeId, BusinessTime).Status);
        if (label != "Fix")
            Assert.Equal(status, _source.Adopted("A", A, original.CodeId, BusinessTime).Status);
    }

    [Fact]
    public void AdoptionNeedsASeparateReceiptAndKeepsOriginalEvidenceIntact()
    {
        var before = Lookup("Fix");
        var after = _source.Adopted("A", A, before.CodeId, BusinessTime);
        Assert.Empty(before.ProductId);
        Assert.Equal("Identified", after.Status);
        Assert.Equal("A-P17", after.ProductId);
        Assert.Equal("M2", after.MappingVersion);
        Assert.Equal("TEST-REF-ADOPT", after.EvidenceRef);
        Assert.Equal(before.PhysicalItemId, after.PhysicalItemId);
        Assert.Equal("MissingMapping", Lookup("Fix").Status);
        Assert.Equal("Restricted", Lookup("Frozen").Status);
    }

    [Fact]
    public void DuplicatePeriodsMalformedEdgesAndMissingProofAreNotUsable()
    {
        var link = _feed.Links[0];
        var wrong = _feed with { Links = _feed.Links.SetItem(0, link with { Type = "未经确认" }) };
        var source = new SampleTraceSource(new CodeSnapshot(wrong), new Clock());
        Assert.Equal("Broken", source.Recheck("A", A, "A-Cap", BusinessTime).Status);
        var duplicate = _feed with { Links = _feed.Links.Add(link), LinkCount = _feed.LinkCount + 1 };
        var doubleLink = new SampleTraceSource(new CodeSnapshot(duplicate), new Clock());
        Assert.Equal("Overlap", doubleLink.Recheck("A", A, "A-Bottle", BusinessTime).Status);
        Assert.Throws<InvalidOperationException>(() => new CodeSnapshot(_feed with
            { Periods = [_feed.Periods[0], _feed.Periods[1] with { From = Changed.AddHours(-1) }] }));
        Assert.Throws<InvalidOperationException>(() => new CodeSnapshot(_feed with
            { Links = _feed.Links.SetItem(0, link with { Evidence = "" }) }));
    }

    [Fact]
    public void FailedPublicationKeepsThePreviouslyVerifiedRootsAndRecoveryIsReplayable()
    {
        var changed = _feed with { Sequence = 2, Periods = [_feed.Periods[0], _feed.Periods[1] with { Version = "R3" }] };
        Assert.Throws<InvalidOperationException>(() => _source.Publish(changed with { Published = false }, 1));
        Assert.Throws<InvalidOperationException>(() => _source.Publish(changed with { Facts = changed.Facts.RemoveAt(0) }, 1));
        Assert.Throws<InvalidOperationException>(() => _source.Publish(changed with { Links = [] }, 1));
        Assert.Equal("R2", Lookup("Cap").Current.RelationVersion);
        Assert.True(_source.Publish(changed, 1));
        Assert.True(_source.Publish(changed, 1));
        Assert.False(_source.Publish(_feed, 2));
        Assert.False(_source.Publish(_feed with { Sequence = 2 }, 1));
        Assert.Equal("R3", Lookup("Cap").Current.RelationVersion);
        Assert.True(_source.Publish(_feed with { Sequence = 3 }, 2));
        Assert.Equal("R2", Lookup("Cap").Current.RelationVersion);
    }

    [Fact]
    public void NewVersionCannotRewriteClosedHistoryOrReassignAStableIdentifier()
    {
        var moved = _feed.Links.First(e => e.Parent == "A-CaseA" && e.Child == "A-Box");
        var rewritten = _feed with
        {
            Sequence = 2,
            Links = _feed.Links.Replace(moved, moved with { Parent = "A-CaseB" })
        };
        Assert.False(_source.Publish(rewritten, 1));
        var target = _feed.Facts.First(c => c.Id == "A-Cap");
        Assert.False(_source.Publish(_feed with
        {
            Sequence = 2,
            Facts = _feed.Facts.Replace(target, target with { Item = "A-Other" })
        }, 1));
        Assert.Equal("A-CaseA", Lookup("Cap").RootCodeId);
        Assert.Equal("A-CaseB", Lookup("Cap").Current.RootCodeId);
    }

    [Fact]
    public void SourceProofAndAuthorizationContextCannotBeFabricatedThroughAmbiguousG1Links()
    {
        var fact = _feed.Facts[0];
        foreach (var node in new[]
        {
            fact.Origin with { Confidence = "多候选" }, fact.Origin with { Company = "B" },
            fact.Origin with { Instance = "OTHER" }, fact.Origin with { Published = "" },
            fact.Origin with { Seen = "" }, fact.Origin with { Round = "" }
        })
        {
            Assert.Throws<InvalidOperationException>(() => new CodeSnapshot(_feed with
                { Facts = _feed.Facts.SetItem(0, fact with { Origin = node }) }));
        }
        var maximum = new string('0', 256);
        var snapshot = new CodeSnapshot(_feed with { Facts = _feed.Facts.SetItem(0, fact with { Original = maximum }) });
        var source = new SampleTraceSource(snapshot, new Clock());
        Assert.Equal("Identified", source.Resolve("A", A, maximum, BusinessTime).Status);
        Assert.Equal("Unknown", source.Resolve("A", A, maximum + "0", BusinessTime).Status);
    }

    [Fact]
    public void ConcurrentSwitchPinsOneCompleteGraphAndConsumersCannotMutateIt()
    {
        var changed = _feed with
        {
            Sequence = 2,
            Periods = [_feed.Periods[0], _feed.Periods[1] with { Version = "R3" }],
            Links = [.. _feed.Links.Select(e => e.Parent == "A-CaseB" && e.From == Changed
                ? e with { Parent = "A-CaseA" } : e)]
        };
        Parallel.For(0, 100, i =>
        {
            if (i == 10) Assert.True(_source.Publish(changed, 1));
            var result = Lookup("Cap");
            Assert.Equal("R1", result.Historical.RelationVersion);
            Assert.Equal("A-CaseA", result.RootCodeId);
            Assert.Equal(result.Current.RelationVersion == "R3" ? "A-CaseA" : "A-CaseB", result.Current.RootCodeId);
            Assert.Equal(7, result.Current.Nodes.Length);
            Assert.Equal(6, result.Current.Edges.Count(e => e.Status == "Active"));
            result.Current.Nodes[0] = new("forged", "", "", "");
        });
        Assert.Equal("R3", Lookup("Cap").Current.RelationVersion);
        Assert.DoesNotContain(Lookup("Cap").Current.Nodes, n => n.CodeId == "forged");
    }
}
