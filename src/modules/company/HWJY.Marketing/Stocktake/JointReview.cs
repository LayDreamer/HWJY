using System.Globalization;
using HWJY.Data.Contracts;
using HWJY.Marketing.Contracts;

namespace HWJY.Marketing.Stocktake;

// A proof is local to a single operation. No client-supplied result or previous review authorizes a write.
internal sealed class JointReview
{
    private readonly string _digest;
    private readonly long _issued;
    internal int Calls { get; }

    private JointReview(Sheet task, int calls)
    {
        _digest = Store.Hash(Session.Json(task));
        _issued = Environment.TickCount64;
        Calls = calls;
    }

    internal static bool Checks(object input) => input is ReviewInput { Decision: "finance" or "approve" } or CheckInput;
    internal static bool Required(Sheet task) =>
        task.Snapshot.SourceInstance == "SYN-A" || task.Snapshot.SourceKey.StartsWith("LINE-", StringComparison.Ordinal) ||
        task.Plan is { ProductCode: "00017", Category: "channel1", Warehouse: "W01", Period: "2026-10" }
        && task.Snapshot.Ledger == "LAB-850802000000000001-51001"
        && SameTime(task.Plan.Cutoff, "2026-10-31T15:59:59Z");

    internal static StockFault Changed() => new("Authority","snapshot","隔离联验来源、权限或版本不符，请重新核实");
    internal static StockFault Unavailable() => new("Upstream","snapshot","联验请求未能完成，请核对上游会话和服务后重试");

    internal static void RequireMatch(JointReview? proof, Sheet task)
    {
        if (proof == null || Environment.TickCount64 - proof._issued > 5000 ||
            proof._digest != Store.Hash(Session.Json(task))) throw Changed();
    }

    private static bool SameTime(string? value, string expected) =>
        DateTimeOffset.TryParseExact(value, ["yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'"],
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var result) &&
        result == DateTimeOffset.Parse(expected, CultureInfo.InvariantCulture);

    private static bool Exact(string? value, int expected) =>
        value != null && System.Text.RegularExpressions.Regex.IsMatch(value, @"\A[0-9]{1,14}(\.[0-9]{1,4})?\z") &&
        decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed) && parsed == expected;

    // Only these two rows authorize this split lab. Awaiting is a local test observation, never adoption.
    internal static async Task<JointReview> VerifyAsync(Sheet task, ICodeTrace trace, IUnitReviewLookup units,
        CancellationToken cancellation)
    {
        var s = task.Snapshot;
        var p = task.Plan;
        var count = task.Count;
        const string seen = "2026-11-01T00:00:00Z";
        var factor = p.BatchId switch { "OLD-01" => 6, "NEW-01" => 12, _ => throw Changed() };
        if (p.ProductCode != "00017" || s.SourceInstance != "SYN-A" || s.ProductId != "41001" ||
            s.SourceKey != (factor == 6 ? "LINE-61" : "LINE-62") || s.MappingVersion != "101" ||
            s.RelationVersion != "R2" || s.SourceStatus != "Verified" || s.Alerts.Length != 0 ||
            s.UnitRuleVersion != (factor == 6 ? "A04-OLD-6" : "SYN-U02") || s.StandardUnit != "瓶" ||
            !SameTime(p.Cutoff, "2026-10-31T15:59:59Z") || s.EvidenceRef != "TEST-REF-01" ||
            count == null || count.Coded != 2 * factor || count.PhysicalIds.Length != count.Coded ||
            count.Alerts.Length != 0 || !s.OwnershipClear || !s.RightsCleared)
            throw Changed();

        // Deliberately omit Version. A versioned read would silently accept superseded history.
        var query = new ReviewLookup("401", "189097691009093", s.SourceInstance, s.SourceKey, p.ProductCode,
            p.BatchId, p.Cutoff, "2.0000", "箱");
        int calls = 0;
        async Task CheckUnits()
        {
            var row = await units.LookupAsync(query).WaitAsync(cancellation);
            ++calls;
            if (row == null || row.SubjectId != query.SubjectId || row.OrgId != query.OrgId ||
                row.Company != "SYN-CO-01" || row.ProductKey != "GOODS-17" || row.DocumentType != "Sale" ||
                row.Basis != "SYN-BASIS-" + s.UnitRuleVersion || row.ProposalRef != null ||
                row.SourceInstance != s.SourceInstance || row.SourceKey != s.SourceKey || row.ProductCode != p.ProductCode ||
                row.ProductId != s.ProductId || row.BatchId != p.BatchId || row.EvidenceRef != s.EvidenceRef ||
                row.SourceVersion != "I01-PUB-01" || row.MappingVersion != s.MappingVersion ||
                row.Status != "Awaiting" || row.Version != 1 || row.Adoption != null || row.AdoptionRef != null ||
                row.Disposal || row.Reason != null || row.UnitRuleVersion != s.UnitRuleVersion ||
                !SameTime(row.OccurredAt,p.Cutoff) || !SameTime(row.ObservedAt,seen) ||
                !SameTime(row.ValidFrom,s.ValidFrom) || !SameTime(row.ValidUntil,s.ValidUntil) ||
                !Exact(row.Quantity,2) || row.Unit != "箱" || !Exact(row.Factor,factor) ||
                !Exact(row.StandardQuantity,count.Coded) || row.StandardUnit != s.StandardUnit)
                throw Changed();
        }

        async Task Identify(string alias, int box, string kind, string physical)
        {
            string prefix = $"I01-{p.BatchId}-";
            var result = await trace.IdentifyAsync(new SceneInput("73031001","00"+prefix+alias,p.Cutoff,"M08"))
                .WaitAsync(cancellation);
            ++calls;
            if (result == null || result.Status != "Identified" || result.CodeId != prefix+alias ||
                result.ProductId != s.ProductId || result.BatchId != p.BatchId || result.CodeType != kind ||
                result.SourceInstance != s.SourceInstance || result.EvidenceRef != s.EvidenceRef ||
                result.MappingVersion != s.MappingVersion || result.RelationVersion != s.RelationVersion ||
                result.RootCodeId != $"{prefix}BOX-{box:D2}" || result.PhysicalItemId != physical ||
                !SameTime(result.OccurredAt,p.Cutoff) || !SameTime(result.ObservedAt,seen))
                throw Changed();
        }

        try
        {
            cancellation.ThrowIfCancellationRequested();
            await CheckUnits();
            var pending = count.PhysicalIds.ToHashSet(StringComparer.Ordinal);
            foreach (var group in SamplePacking.Manifest(p.BatchId).Where(row => row.Box <= 2).GroupBy(row => row.Box))
            {
                if (group.Count() != factor) throw Changed();
                string box = $"BOX-{group.Key:D2}";
                await Identify(box,group.Key,"箱",$"I01-{p.BatchId}-{box}");
                foreach (var (_, bottle) in group)
                {
                    string physical = SamplePacking.Physical(s.ProductId,p.BatchId,bottle);
                    if (!pending.Remove(physical)) throw Changed();
                    await Identify($"BOT-{bottle:D2}",group.Key,"瓶",physical);
                }
            }
            if (pending.Count != 0) throw Changed();
            await CheckUnits();
            cancellation.ThrowIfCancellationRequested();
            return new JointReview(task,calls);
        }
        catch (StockFault) { throw; }
        catch (Exception) { throw Unavailable(); }
    }
}
