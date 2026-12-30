using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using HWJY.Data.Contracts;
using HWJY.Marketing.Contracts;

namespace HWJY.Marketing.CodeTrace;

// Only a server-selected profile may define a domain. The candidate has exactly one confirmed
// normalization (ordinal identity). Neither a URL, a prefix nor a caller hint selects a domain.
internal sealed record CodeDomain(string Subject, string Org, string Instance, string Name);
internal sealed record CodeFact(CodeDomain Domain, string Id, string Original, string Kind, string Item,
    string Product, string ProductCode, string ProductName, string Batch, string MappingVersion, string Evidence, EvidenceNode Origin,
    string ActivityRef = "", string ActivityStatus = "", bool Restricted = false,
    DateTimeOffset? Expires = null)
{
    internal string SourceKey => Origin.Id;
    public override string ToString() => nameof(CodeFact);
}

internal sealed record PackingLink(string Parent, string Child, string Type, DateTimeOffset From,
    DateTimeOffset Until, string Evidence, bool Revoked = false);

internal sealed record PackingPeriod(string Version, DateTimeOffset From, DateTimeOffset Until);

internal sealed record PublishedCodes(long Sequence, DateTimeOffset Observed, bool Published,
    int FactCount, int LinkCount, ImmutableArray<CodeFact> Facts, ImmutableArray<PackingLink> Links,
    ImmutableArray<PackingPeriod> Periods)
{
    // A replacement may close the current period or add new ones, but cannot rewrite a closed
    // period or silently reuse an existing code id for a different object.
    internal bool PreservesHistory(PublishedCodes prior)
    {
        var cutoff = prior.Periods[^1].From;
        var closed = prior.Periods.Length - 1;
        if (Periods.Length <= closed || Periods[closed].From != cutoff ||
            !Periods.Take(closed).SequenceEqual(prior.Periods.Take(closed)) ||
            prior.Facts.Except(Facts).Any()) return false;

        static IEnumerable<PackingLink> Earlier(PublishedCodes feed, DateTimeOffset boundary) =>
            feed.Links.Where(link => link.From < boundary).Select(link => link.Until <= boundary
                ? link : link with { Until = boundary });
        var oldCounts = Earlier(prior, cutoff).CountBy(link => link).ToDictionary();
        var newCounts = Earlier(this, cutoff).CountBy(link => link).ToDictionary();
        return oldCounts.Count == newCounts.Count &&
               oldCounts.All(pair => newCounts.GetValueOrDefault(pair.Key) == pair.Value);
    }

    internal bool SameAs(PublishedCodes other) =>
        Sequence == other.Sequence && Observed == other.Observed && Published == other.Published &&
        FactCount == other.FactCount && LinkCount == other.LinkCount &&
        Facts.SequenceEqual(other.Facts) && Links.SequenceEqual(other.Links) && Periods.SequenceEqual(other.Periods);
}

// One read pins a complete publication, including all periods, code index and precomputed roots.
// Index material is process-local. Never return or persist original text or a reusable fingerprint.
internal sealed class CodeSnapshot
{
    internal PublishedCodes Feed { get; }
    internal IReadOnlyDictionary<string, CodeFact> ById { get; }
    private readonly ILookup<(string Subject, string Org), CodeDomain> _scopes;
    private readonly ILookup<(CodeDomain Domain, string Hash), CodeFact> _index;
    private readonly Func<string, string> _hash;
    private readonly PackingGraph[] _graphs;

    private static bool HasSourceProof(CodeFact fact, DateTimeOffset observed) =>
        fact.Domain.Instance == fact.Origin.Instance && fact.Domain.Subject == fact.Origin.Company &&
        !string.IsNullOrWhiteSpace(fact.Origin.Round) && !string.IsNullOrWhiteSpace(fact.Origin.Table) &&
        fact.Origin.Confidence == "样例已核实关联" &&
        DateTimeOffset.TryParse(fact.Origin.Seen, CultureInfo.InvariantCulture, DateTimeStyles.None, out var seen) &&
        DateTimeOffset.TryParse(fact.Origin.Published, CultureInfo.InvariantCulture, DateTimeStyles.None, out var released) &&
        seen <= released && released <= observed;

    internal CodeSnapshot(PublishedCodes feed, Func<string, string>? hash = null)
    {
        var periods = feed.Periods;
        if (!feed.Published || feed.Sequence <= 0 || feed.Observed == default ||
            feed.Facts.IsDefaultOrEmpty || feed.Links.IsDefault || periods.IsDefaultOrEmpty ||
            feed.FactCount != feed.Facts.Length || feed.LinkCount != feed.Links.Length ||
            feed.Facts.Any(c => string.IsNullOrWhiteSpace(c.Evidence) || string.IsNullOrWhiteSpace(c.Id) ||
                !HasSourceProof(c, feed.Observed) ||
                string.IsNullOrWhiteSpace(c.Product) != string.IsNullOrWhiteSpace(c.MappingVersion) ||
                string.IsNullOrWhiteSpace(c.SourceKey) || string.IsNullOrWhiteSpace(c.Original) ||
                string.IsNullOrWhiteSpace(c.Item) || string.IsNullOrWhiteSpace(c.Batch) ||
                string.IsNullOrWhiteSpace(c.Domain.Instance) || string.IsNullOrWhiteSpace(c.Domain.Name) ||
                string.IsNullOrWhiteSpace(c.Domain.Org) || string.IsNullOrWhiteSpace(c.Domain.Subject)) ||
            feed.Facts.DistinctBy(c => c.Id).Count() != feed.Facts.Length ||
            periods.DistinctBy(p => p.Version).Count() != periods.Length ||
            periods.Any(p => p.From >= p.Until || string.IsNullOrWhiteSpace(p.Version)) ||
            periods.Skip(1).Where((p, i) => periods[i].Until != p.From).Any() ||
            feed.Links.Any(e => string.IsNullOrWhiteSpace(e.Evidence) || e.From >= e.Until ||
                !periods.Any(p => p.From == e.From) || !periods.Any(p => p.Until == e.Until)))
            throw new InvalidOperationException("CodeTrace.IncompletePublication");

        Feed = feed;
        var key = RandomNumberGenerator.GetBytes(32);
        _hash = hash ?? (value => Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(value))));
        ById = feed.Facts.ToImmutableDictionary(c => c.Id, StringComparer.Ordinal);
        _scopes = feed.Facts.Select(c => c.Domain).Distinct().ToLookup(d => (d.Subject, d.Org));
        _index = feed.Facts.ToLookup(c => (c.Domain, _hash(c.Original)));
        _graphs = periods.Select(p => new PackingGraph(this, p)).ToArray();
    }

    internal IEnumerable<CodeFact> Lookup(string subject, string org, string value)
    {
        var hash = _hash(value);
        return _scopes[(subject, org)].SelectMany(domain => _index[(domain, hash)])
            .Where(c => string.Equals(value, c.Original, StringComparison.Ordinal));
    }

    internal TraceGraph Graph(CodeFact fact, DateTimeOffset at) =>
        _graphs.FirstOrDefault(g => g.Contains(at))?.Read(fact, at)
        ?? new(at.UtcDateTime.ToString("O"), "", "", "Stale", "业务时点没有有效发布版，请核对时点或补证。", [], []);
}
