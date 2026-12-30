using HWJY.Data.Contracts;

namespace HWJY.Marketing.CodeTrace;

/// <summary>
/// Synthetic input for the opt-in, local Host only. Model published references with the G1
/// EvidenceNode contract. IProductTrace alone lacks exact code, physical identity and timed edges.
/// No collector, business transaction, award record or live Data table is consulted here.
/// </summary>
internal static class SamplePublication
{
    internal static PublishedCodes Build()
    {
        var from = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var move = from.AddYears(1);
        var until = from.AddYears(10);
        var observed = move.AddMonths(1);
        List<CodeFact> facts = [];
        List<PackingLink> links = [];
        foreach (var (subject, org) in new[] { ("A", "73031001"), ("B", "73031002") })
        {
            string Id(string name) => subject + "-" + name;
            void Add(string label, string kind = "箱", string? item = null, bool historical = false,
                string? text = null, bool restricted = false, DateTimeOffset? expires = null)
            {
                var domain = new CodeDomain(subject, org, (historical ? "NANDA-" : "ETS-") + subject,
                    historical ? "NANDA-LEGACY" : "ETS-PACK");
                var alternate = label == "Variant";
                var product = label == "Fix" ? "" : Id(alternate ? "P18" : "P17");
                var seen = observed.UtcDateTime.ToString("O");
                var evidence = new EvidenceNode(domain.Instance, subject, historical ? "CodeRelation" : "Packaging",
                    Id($"ROW-{facts.Count + 1:D3}"), "S1", seen, seen, "0",
                    "来源主键", "样例已核实关联");
                var reference = label is "Cap" or "Bottle" && subject == "A" ? "TEST-REF-01" : Id("REF-" + label);
                var activity = kind == "历史活动码";
                facts.Add(new(domain, Id(label), string.Concat("00", text ?? label, "-17"), kind,
                    Id("ITEM-" + (item ?? label)), product, alternate ? "00018" : "00017",
                    alternate ? "样例酒 · 375mL" : "样例酒 · 500mL",
                    label switch { "New" => "NEW-01", "Variant" => "NO-RULE", _ => "OLD-01" },
                    product == "" ? "" : "M1", reference, evidence, activity ? Id("ACT-15-OBS-1") : "",
                    activity ? "历史扫码凭据，兑付待核" : "", restricted, expires));
            }
            void Link(string parent, string child, string type, DateTimeOffset? start = null,
                DateTimeOffset? end = null, bool revoked = false)
            {
                links.Add(new(Id(parent), Id(child), type, start ?? from, end ?? until,
                    Id($"PACK-{links.Count + 1:D3}"), revoked));
            }

            Add("CaseA");
            Add("CaseB");
            foreach (var suffix in new[] { "", "2" })
            {
                Add("Cap" + suffix, "盖", "Bottle" + suffix);
                Add("Bottle" + suffix, "瓶");
                Add("Box" + suffix, "盒");
                Link("Bottle" + suffix, "Cap" + suffix, "盖瓶关联");
                Link("Box" + suffix, "Bottle" + suffix, "瓶入盒");
                Link("CaseA", "Box" + suffix, "盒入箱", end: move);
                Link("CaseB", "Box" + suffix, "盒入箱", start: move);
            }
            Link("CaseB", "Box", "盒入箱", end: move, revoked: true);

            Add("Nanda", "历史活动码", "Legacy", historical: true);
            Add("LegacyBox", "盒", "Legacy", historical: true);
            Add("LegacyCase", historical: true);
            Link("LegacyBox", "Nanda", "活动码关联");
            Link("LegacyCase", "LegacyBox", "盒入箱");
            Add("New");
            Add("Variant");
            Add("Fix");
            Add("Frozen", restricted: true);
            Add("Stale", expires: move);
            Add("TwinETS", text: "Twin");
            Add("TwinND", text: "Twin", historical: true);
            Add("Double1", text: "Double");
            Add("Double2", text: "Double");

            Add("Loop", "盒");
            Add("LoopPack");
            Link("LoopPack", "Loop", "盒入箱");
            Link("Loop", "LoopPack", "盒入箱");
            Add("Break", "盒");
            Link("Missing", "Break", "盒入箱");
            Add("Overlap", "盒");
            Add("Parent1");
            Add("Parent2");
            Link("Parent1", "Overlap", "盒入箱");
            Link("Parent2", "Overlap", "盒入箱", start: move);
            Add("Cross", "盒");
            Add("OtherPack");
            links.Add(new((subject == "A" ? "B" : "A") + "-OtherPack", Id("Cross"),
                "盒入箱", from, until, Id("REF-CROSS")));
        }
        if (SamplePacking.Enabled("A03"))
        {
            observed = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
            AddSplitSample(facts, links, move, until, observed);
        }
        return new(1, observed, true, facts.Count, links.Count, [.. facts], [.. links],
            [new("R1", from, move), new("R2", move, until)]);
    }

    // The M08 client receives no graph or raw row. Each bottle and cap has its
    // own published identity. A packaging root alone cannot attest to its contents.
    private static void AddSplitSample(List<CodeFact> facts, List<PackingLink> links,
        DateTimeOffset start, DateTimeOffset end, DateTimeOffset observed)
    {
        var domain = new CodeDomain("A", "73031001", "SYN-A", "ETS-PACK");
        var stamp = observed.UtcDateTime.ToString("O");
        const string reference = "TEST-REF-01";
        int[] caps = [1, 2, 3, 4, 5, 6, 7, 8];
        foreach (var batch in new[] { "OLD-01", "NEW-01" })
        {
            string Add(string alias, string kind, string? physical = null)
            {
                var id = $"I01-{batch}-{alias}";
                var source = new EvidenceNode("SYN-A", "A", "Packaging", "ROW-" + id,
                    "I01-PUB-01", stamp, stamp, "101", "来源主键", "样例已核实关联");
                facts.Add(new(domain, id, "00" + id, kind, physical ?? id,
                    "41001", "00017", "样例酒 · 500mL", batch, "101", reference, source));
                return id;
            }
            foreach (var group in SamplePacking.Manifest(batch).GroupBy(row => row.Box))
            {
                var box = Add($"BOX-{group.Key:D2}", "箱");
                foreach (var (_, member) in group)
                {
                    var physical = SamplePacking.Physical("41001", batch, member);
                    var pack = Add($"PACK-{member:D2}", "盒", physical);
                    var bottle = Add($"BOT-{member:D2}", "瓶", physical);
                    links.Add(new(box, pack, "盒入箱", start, end, reference));
                    links.Add(new(pack, bottle, "瓶入盒", start, end, reference));
                    if (caps.Contains(member))
                        links.Add(new(bottle, Add($"CAP-{member:D2}", "盖", physical), "盖瓶关联", start, end, reference));
                }
            }
        }
    }
}
