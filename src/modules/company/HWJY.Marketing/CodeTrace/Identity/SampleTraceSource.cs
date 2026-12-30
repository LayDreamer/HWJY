using HWJY.Marketing.Contracts;

namespace HWJY.Marketing.CodeTrace;

/// <summary>
/// Local-only provider. Subject and org must come from the authenticated server scope.
/// Adoption is determined by the caller's committed review receipt, never a request flag.
/// </summary>
public sealed class SampleTraceSource
{
    private CodeSnapshot _live;
    private readonly TimeProvider _clock;

    public SampleTraceSource() : this(new CodeSnapshot(SamplePublication.Build()), TimeProvider.System) { }

    internal SampleTraceSource(CodeSnapshot snapshot, TimeProvider clock)
    {
        _live = snapshot;
        _clock = clock;
    }

    // Compile before publishing. Replays must be byte-for-byte equivalent in business content.
    // A failed or losing writer cannot alter the last complete publication; recovery can retry
    // or publish a complete prior set with a new sequence, retaining all historical periods.
    internal bool Publish(PublishedCodes candidate, long expectedSequence)
    {
        var previous = Volatile.Read(ref _live);
        var feed = previous.Feed;
        if (candidate.Sequence == feed.Sequence) return feed.SameAs(candidate);
        if (feed.Sequence != expectedSequence || candidate.Sequence <= feed.Sequence ||
            candidate.Observed < feed.Observed || candidate.Periods.IsDefaultOrEmpty ||
            candidate.Periods[0].From != feed.Periods[0].From ||
            candidate.Periods[^1].Until < feed.Periods[^1].Until) return false;
        var next = new CodeSnapshot(candidate);
        if (!candidate.PreservesHistory(feed)) return false;
        return Interlocked.CompareExchange(ref _live, next, previous) == previous;
    }

    public TraceResult Resolve(string subjectId, string orgId, string rawCode, DateTimeOffset occurredAt)
    {
        var snapshot = Volatile.Read(ref _live);
        var now = _clock.GetUtcNow();
        if (string.IsNullOrWhiteSpace(rawCode) || rawCode.Length > 256 || rawCode.Any(char.IsControl))
            return Unresolved(occurredAt, now);
        var found = snapshot.Lookup(subjectId, orgId, rawCode).Take(2).ToArray();
        if (found.Length != 1)
            return Unresolved(occurredAt, now, found.Length > 1,
                found.Length > 1 && found[0].Domain != found[1].Domain);
        return Read(snapshot, found[0], occurredAt, now, false);
    }

    public TraceResult Recheck(string subjectId, string orgId, string codeId, DateTimeOffset occurredAt) =>
        ById(subjectId, orgId, codeId, occurredAt, false);

    public TraceResult Adopted(string subjectId, string orgId, string codeId, DateTimeOffset occurredAt) =>
        ById(subjectId, orgId, codeId, occurredAt, true);

    private TraceResult ById(string subject, string org, string id, DateTimeOffset at, bool adopted)
    {
        var snapshot = Volatile.Read(ref _live);
        var now = _clock.GetUtcNow();
        if (string.IsNullOrEmpty(id) || !snapshot.ById.TryGetValue(id, out var fact) ||
            fact.Domain.Subject != subject || fact.Domain.Org != org) return Unresolved(at, now);
        var matches = snapshot.Lookup(subject, org, fact.Original).Take(2).ToArray();
        if (matches.Length != 1) return Unresolved(at, now, true, matches[0].Domain != matches[1].Domain);
        return Read(snapshot, fact, at, now, adopted && id == subject + "-Fix");
    }

    private static TraceResult Read(CodeSnapshot snapshot, CodeFact fact, DateTimeOffset at,
        DateTimeOffset now, bool adopted)
    {
        var historical = snapshot.Graph(fact, at);
        var current = snapshot.Graph(fact, now);
        var issue = historical.Status != "Identified" ? historical : current;
        var product = adopted ? fact.Domain.Subject + "-P17" : fact.Product;
        var status = issue.Status;
        var reason = issue.Reason;
        if (at > now || snapshot.Feed.Observed > now)
            (status, reason) = ("Stale", "业务时点或观察时间超出当前可核验范围。");
        else if (status == "Identified" && product == "")
            (status, reason) = ("MissingMapping", "缺少已确认商品映射，请提交原始凭据核查。");
        return new(fact.Id, fact.Item, historical.RootCodeId, product, fact.Batch, historical.RelationVersion,
            fact.Origin.Seen, status, reason,
            adopted ? "TEST-REF-ADOPT" : fact.Evidence, fact.Domain.Instance, fact.SourceKey, fact.Domain.Name,
            fact.Kind, fact.ProductCode, fact.ProductName, fact.Origin.Round, adopted ? "M2" : fact.MappingVersion,
            fact.ActivityRef, fact.ActivityStatus, historical.At, historical, current);
    }

    private static TraceResult Unresolved(DateTimeOffset at, DateTimeOffset now, bool ambiguous = false,
        bool acrossDomains = false)
    {
        var status = ambiguous ? "Ambiguous" : "Unknown";
        var reason = acrossDomains ? "两源同文，缺少唯一归属凭据。" :
            ambiguous ? "码域内存在多条同文记录，请核查原始凭据。" : "当前范围内未找到可核验的已发布记录。";
        TraceGraph Empty(DateTimeOffset time) => new(time.UtcDateTime.ToString("O"), "", "", status, reason, [], []);
        return new("", "", "", "", "", "", "", status, reason, "", "", "", "", "", "", "", "", "", "", "",
            at.UtcDateTime.ToString("O"), Empty(at), Empty(now));
    }
}
