using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HWJY.Marketing.Stocktake;

/// <summary>
/// Isolated A03/A04 and ledger observations. This adapter accepts aliases only. No live
/// lookups, stock writes or inference from G1 outbound documents or campaign scans.
/// </summary>
internal static class SampleCatalog
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private const string From = "2026-01-01T00:00:00+08:00";
    private const string Until = "2027-01-01T00:00:00+08:00";
    private const string Relation = "A03-REL-1";

    internal static bool IsReference(string? value, string prefix = "TEST-REF-") =>
        value != null && value.Length == prefix.Length + 2 && value.StartsWith(prefix, StringComparison.Ordinal)
        && char.IsAsciiDigit(value[^2]) && char.IsAsciiDigit(value[^1]) && !value.EndsWith("00", StringComparison.Ordinal);

    private static DateTimeOffset BusinessTime(Plan plan)
    {
        // Require an explicit offset. Never let the host timezone choose the accounting period.
        string? value = plan.Cutoff;
        if (value?.EndsWith('Z') == true) value = value[..^1] + "+00:00";
        if (!DateTimeOffset.TryParseExact(value, ["yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm:ss.FFFzzz"],
                Invariant, DateTimeStyles.None, out var at)
            || at.Ticks % TimeSpan.TicksPerMillisecond != 0
            || at < DateTimeOffset.Parse(From, Invariant) || at >= DateTimeOffset.Parse(Until, Invariant))
            throw new StockFault("CUTOFF", "plan.cutoff", "截止点须带时区，最多毫秒，且在北京时间 2026 年样本有效期内");
        var local = at.ToOffset(TimeSpan.FromHours(8));
        if (local.ToString("yyyy-MM", Invariant) != plan.Period)
            throw new StockFault("PERIOD", "plan.period", "期间必须与截止点的北京时间月份一致");
        return local;
    }

    // Immutable comparison dimensions. Two ledgers must never contribute to the same observation.
    private static string Scope(Plan p, string ledger, string product, string unit) =>
        string.Join("|", ledger, p.Category, p.Period, p.Warehouse, p.Bin, product, p.BatchId,
            unit, BusinessTime(p).UtcTicks.ToString(Invariant), p.ScopeVersion);

    private static bool Joint(Plan p, string ledger) =>
        SamplePacking.Enabled("A05") && ledger == "LAB-850802000000000001-51001" &&
        p.ProductCode == "00017" && p.Category == "channel1" && p.Warehouse == "W01" &&
        p.Period == "2026-10" && BusinessTime(p) == DateTimeOffset.Parse("2026-10-31T15:59:59Z", Invariant);

    private static string OriginalRow(string batch) =>
        batch switch { "OLD-01" => "LINE-61", "NEW-01" => "LINE-62", _ => "LINE-63" };

    internal static bool Matches(Plan p, Snapshot s) =>
        (Joint(p, s.Ledger) ? OriginalRow(p.BatchId) : p.ProductCode) == s.SourceKey && s.StandardUnit == "瓶" &&
        Scope(p, s.Ledger, s.ProductId, s.StandardUnit) == s.ScopeKey;

    private static string Rule(string batch) => batch switch
    {
        "OLD-01" => "A04-OLD-6",
        "NEW-01" => "A04-NEW-12",
        _ => "UNAVAILABLE"
    };

    internal static Snapshot Freeze(Plan p, string subjectId, string orgId)
    {
        var at = BusinessTime(p);
        var ledger = $"LAB-{orgId}-{subjectId}";
        bool joint = Joint(p, ledger);
        var product = joint ? "41001" : $"P-{orgId}-{subjectId}-{p.ProductCode}";
        string authority = p.Warehouse == "W04" ? "PENDING" : at.Month <= 6 ? "NC" : "EAS";
        string version = $"{authority}-{p.Period}-V1";
        int? book = p.Warehouse switch { "W02" => 17, "W03" => 0, "W04" => null, _ => 100 };
        string scope = Scope(p, ledger, product, "瓶");
        string evidence = p.Warehouse is "W04" or "W09" ? "" : "TEST-REF-01";
        string rule = Rule(p.BatchId);

        // Only a verified and normalized observation may enter a gap. Raw ETS count is separate.
        int? nanda = p.Warehouse switch { "W10" => null, "W05" => 96, _ => book ?? 100 };
        int? raw = p.Warehouse switch { "W01" => 108, "W05" => 105, _ => book ?? 100 };
        int? comparable = p.Warehouse switch { "W08" => null, "W05" => 98, _ => book ?? 100 };
        string etsScope = p.Warehouse == "W11" ? scope + "|OTHER-CUTOFF" : scope;
        List<string> alerts = [];
        if (etsScope != scope)
        {
            comparable = null;
            alerts.Add("ETS 截止点与清册不一致，须重取同范围快照");
        }
        if (rule == "UNAVAILABLE") alerts.Add("计量规则缺失，待商品核对");
        if (book == null) alerts.Add("财务权威来源待核");
        if (evidence == "") alerts.Add("账面凭据缺失");
        if (nanda == null) alerts.Add("南大存量缺失");
        if (p.Warehouse == "W08") alerts.Add("ETS 仅有码数，无可比库存量");
        if (book.HasValue && nanda.HasValue && nanda != book) alerts.Add("南大与财务差异待核");
        if (book.HasValue && comparable.HasValue && comparable != book) alerts.Add("ETS 可比量与财务差异待核");
        if (p.Warehouse == "W06") alerts.Add("未清权益清单待核");
        if (p.Warehouse == "W07") alerts.Add("实物归属冲突");
        var snapshot = new Snapshot(ledger, authority, version, evidence, product, "A04-MAP-1", rule, "瓶", book, nanda, raw,
            comparable, p.Warehouse == "W02" ? 4 : 0, p.Warehouse == "W01" ? 1 : 0,
            p.Warehouse != "W06", p.Warehouse != "W07", alerts.ToArray(),
            $"LAB-NANDA-{orgId}", p.ProductCode, scope, From, Until, Relation, alerts.Count == 0 ? "Verified" : "Pending");
        if (!joint) return snapshot;
        return snapshot with
        {
            MappingVersion = "101", SourceInstance = "SYN-A", SourceKey = OriginalRow(p.BatchId),
            RelationVersion = "R2", UnitRuleVersion = p.BatchId == "NEW-01" ? "SYN-U02" : rule,
            ValidFrom = p.BatchId == "NEW-01" ? "2026-07-01T00:00:00Z" : "2026-10-01T00:00:00Z",
            ValidUntil = p.BatchId == "NEW-01" ? "2027-01-01T00:00:00Z" : "2026-11-01T00:00:00Z",
            EtsComparable = rule == "UNAVAILABLE" ? null : comparable
        };
    }

    // A04 contract at the time of the original count, even for a later correction.
    internal static int Normalize(Plan p, Snapshot s, CountLine line, string field)
    {
        var expected = Joint(p, s.Ledger) ? Freeze(p, "51001", "850802000000000001") : null;
        if (s.UnitRuleVersion == "UNAVAILABLE" || s.UnitRuleVersion != (expected?.UnitRuleVersion ?? Rule(p.BatchId))
            || s.MappingVersion != (expected?.MappingVersion ?? "A04-MAP-1")
            || s.ValidFrom != (expected?.ValidFrom ?? From) || s.ValidUntil != (expected?.ValidUntil ?? Until)
            || expected != null && (s.SourceInstance != expected.SourceInstance || s.ProductId != expected.ProductId))
            throw new StockFault("UNIT_RULE", field + ".unit", "缺少截止点有效的商品映射或批次换算依据");
        int factor = line.Unit switch
        {
            "箱" => s.UnitRuleVersion == "A04-OLD-6" ? 6 : 12,
            "盒" or "瓶" => 1,
            _ => throw new StockFault("UNIT", field + ".unit", "单位仅支持箱、盒或瓶")
        };
        return checked(line.Quantity * factor);
    }

    // A03 returns a set of stable physical identities, irrespective of the packaging used to scan.
    internal static IEnumerable<string> Recognize(Plan p, Snapshot s, CountLine line, int quantity, string field)
    {
        string alias = line.Code ?? "";
        if (alias == "CONFLICT-01")
            throw new StockFault("CODE_CONFLICT", field + ".code", "归属冲突，请凭原单核实后重报");
        string prefix = line.Unit switch { "箱" => "BOX-", "盒" => "PACK-", _ => "BOT-" };
        if (s.RelationVersion != (Joint(p, s.Ledger) ? "R2" : Relation) || !alias.StartsWith(prefix, StringComparison.Ordinal)
            || !int.TryParse(alias.AsSpan(prefix.Length), NumberStyles.None, Invariant, out int index)
            || index is < 1 or > 100 || alias != prefix + index.ToString("D2", Invariant))
            throw new StockFault("UNRECOGNIZED", field + ".code", "未识别或包装层级不符，请查验识别结果");
        var members = SamplePacking.Manifest(p.BatchId)
            .Where(row => line.Unit == "箱" ? row.Box == index : row.Bottle == index)
            .Select(row => SamplePacking.Physical(s.ProductId, p.BatchId, row.Bottle)).ToArray();
        if (members.Length == 0)
            throw new StockFault("CODE_RANGE", field + ".code", "超出本批实物清册，请核实批次");
        if (members.Distinct().Count() != quantity || members.Length != quantity)
            throw new StockFault("PACKING_PENDING", field + ".code", "包装成员不全或有重复，请核对清册");
        return members;
    }
}
