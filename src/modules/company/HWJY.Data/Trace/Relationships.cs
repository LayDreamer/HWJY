using HWJY.Collector.Core;
using HWJY.Data.Contracts;

namespace HWJY.Data;

internal record Finding(Observation Row, string Reason, string Details);
internal record Link(Outbound Line, string ProductKey, HashSet<string> Codes);
internal sealed record Relationships(List<Link> Lines, List<Finding> Findings, TraceSummary Totals)
{
    private static string Alias(string role, string? code) => string.IsNullOrEmpty(code) ? "—" : role + "-" + Digests.Hash(code)[..8];
    public static Relationships Build(Publication pub, string company)
    {
        List<Link> results = [];
        List<Finding> issues = [];
        var companies = pub.Rows("Company").Where(c => c.SourceId == company).ToList();
        List<Observation> Scoped(string table)
        {
            var records = pub.Rows(table);
            foreach (var invalid in records.Where(x => x.Field("company_id") != company))
                issues.Add(new(invalid, "Company", "企业范围不一致"));
            return records.Where(x => x.Field("company_id") == company).ToList();
        }
        var products = Scoped("Product").ToDictionary(p => p.SourceId);
        var tasks = Scoped("PTask").ToDictionary(p => p.SourceId);
        var boxes = pub.Rows("CodeRelation").Where(x => x.Field("parent_id") is null or "0" && tasks.ContainsKey(x.Field("ptask_id") ?? "")).ToList();
        var heads = Scoped("Sheet").Where(h => h.Field("type") == "out" && h.Field("status") is "finish" or "finished").ToDictionary(h => h.SourceId);
        var lines = Scoped("SheetDetail").Where(d => heads.ContainsKey(d.Field("sheet_id") ?? "")).ToList();
        var activities = Scoped("Sails").Select(s => s.SourceId).ToHashSet();
        var references = Scoped("SailsDetail");
        var links = references.Where(a => activities.Contains(a.Field("sails_id") ?? "") && heads.ContainsKey(a.Field("sails_sheet_id") ?? "")).ToList();
        foreach (var bad in references.Except(links)) issues.Add(new(bad, "Activity", "活动或单据关联无效"));
        foreach (var invalid in Scoped("SheetDetail").Except(lines))
            issues.Add(new(invalid, "Sheet", "出库单不在有效范围或状态待核"));
        foreach (var invalid in pub.Rows("CodeRelation").Where(x => !tasks.ContainsKey(x.Field("ptask_id") ?? "")))
            issues.Add(new(invalid, "Task", "包装任务企业或主键不匹配"));
        var packaging = pub.Rows("CodeRelation");
        var unitRows = packaging.Where(u => u.Field("parent_id") is not (null or "0")).ToList();
        foreach (var group in unitRows.GroupBy(x => x.Field("acode"), StringComparer.Ordinal).Where(g => g.Count() > 1))
            issues.Add(new(group.First(), "Slots", "同一企业下活动码位置不唯一"));
        foreach (var group in packaging.GroupBy(x => x.Field("code"), StringComparer.Ordinal).Where(g => g.Count() > 1))
            issues.Add(new(group.First(), "External", "同一企业下包装外码不唯一"));
        var scans = Scoped("SailsScanLog").DistinctBy(e => e.SourceId).ToLookup(e => e.Field("code"), StringComparer.Ordinal);
        var winners = Scoped("Winner").DistinctBy(e => e.SourceId).ToLookup(e => e.Field("code"), StringComparer.Ordinal);
        var boxesByCode = boxes.ToLookup(x => x.Field("code"));
        var parents = boxes.Select(x => (x.SourceId, x.Field("ptask_id"))).ToHashSet();
        var childrenByParent = packaging.ToLookup(x => (x.Field("parent_id"), x.Field("ptask_id")));
        var linksBySheet = links.ToLookup(x => x.Field("sails_sheet_id"));
        foreach (var line in lines)
        {
            var head = heads[line.Field("sheet_id")!];
            var code = line.Field("code");
            var found = string.IsNullOrWhiteSpace(code) ? [] : boxesByCode[code].ToList();
            if (found.Count != 1 || companies.Count != 1)
            {
                issues.Add(new(line, "Packaging", "企业或同码箱不唯一，包装关系已隔离"));
                continue;
            }
            var box = found[0];
            var task = tasks[box.Field("ptask_id")!];
            var productId = task.Field("product_id");
            if (productId == null || !products.TryGetValue(productId, out var p) || line.Field("product_id") != productId ||
                head.Field("product_id") != productId || !int.TryParse(line.Field("count"), out var quantity))
            {
                issues.Add(new(line, "Product", "单据、明细、任务商品或数量待核"));
                continue;
            }
            var children = childrenByParent[(box.SourceId, task.SourceId)].OrderBy(u => long.Parse(u.SourceId)).ToList();
            if (children.Count == 0 || children.Any(u => string.IsNullOrWhiteSpace(u.Field("code")) || string.IsNullOrWhiteSpace(u.Field("acode"))) ||
                children.GroupBy(u => u.Field("code"), StringComparer.Ordinal).Any(g => g.Count() != 1) ||
                children.GroupBy(u => u.Field("acode"), StringComparer.Ordinal).Any(g => g.Count() != 1))
            {
                issues.Add(new(box, "Packaging", "箱内盒码、活动码缺失或不唯一"));
                continue;
            }
            foreach (var reference in linksBySheet[head.SourceId].DistinctBy(a => a.Field("sails_id")))
            {
                var activity = reference.Field("sails_id")!;
                var codes = new HashSet<string>(StringComparer.Ordinal) { code! };
                List<UnitTrace> units = [];
                foreach (var child in children)
                {
                    var slot = child.Field("acode")!;
                    var external = child.Field("code")!;
                    codes.Add(slot); codes.Add(external);
                    var events = scans[slot].Where(e => e.Field("awardSailsID") == activity && e.Field("product_id") == productId)
                        .Select(e => new Scan(e.SourceId, activity, productId, e.Field("create_time"), e.Field("win"), e.Id.ToString())).ToList();
                    var candidates = winners[slot].Select(e => new Candidate(e.SourceId, e.Field("prize_type"), e.Field("win_date"),
                        e.Field("status"), e.Field("delete"), e.Field("delete") == "0" && e.Field("win_date") != null &&
                        e.Field("status") is "1" or "2" or "3", e.Id.ToString())).ToList();
                    units.Add(new(child.SourceId, $"U{units.Count + 1:00}", box.SourceId, Alias("盒", external), Alias("位", slot),
                        1, 1, events, candidates));
                }
                results.Add(new(new(company, companies[0].Field("name") ?? "", productId, p.Field("name") ?? "", p.Field("time"),
                    task.SourceId, task.Field("pack_time"), head.SourceId, head.Field("status")!, head.Field("create_time"), head.Field("io_time"),
                    line.SourceId, line.Field("io_time"), quantity, box.SourceId, Alias("箱", code), activity, reference.SourceId, units, null,
                    pub.Round.ToString(), pub.Inputs, []), p.Key, codes));
            }
        }
        foreach (var child in pub.Rows("CodeRelation").Where(u => u.Field("parent_id") is not (null or "0")))
        {
            if (!parents.Contains((child.Field("parent_id")!, child.Field("ptask_id"))))
                issues.Add(new(child, "Parent", "父子包装不属于同一任务"));
        }
        if (results.Count == 0 && issues.Count == 0 && pub.Tables.Values.SelectMany(records => records).FirstOrDefault() is { } anchor)
            issues.Add(new(anchor, "Incomplete", "缺少可还原的完整活动与出库关联"));
        if (companies.Count != 1 || results.Count == 0 || issues.Count > 0) results.Clear();
        return new(results, issues, Summarize(results.Select(x => x.Line).ToList()) with
        {
            Companies = companies.Count,
            Heads = heads.Count,
            Lines = lines.Count,
            Links = links.Count
        });
    }

    public static TraceSummary Summarize(List<Outbound> rows)
    {
        var units = rows.SelectMany(r => r.Units).ToList();
        return new(rows.DistinctBy(x => x.Company).Count(), rows.DistinctBy(x => x.Sheet).Count(),
            rows.DistinctBy(x => x.Line).Count(), rows.DistinctBy(x => x.Link).Count(),
            rows.DistinctBy(x => x.Line).Sum(x => x.Quantity), rows.DistinctBy(x => x.Box).Count(),
            units.DistinctBy(x => x.Id).Count(), units.DistinctBy(x => (x.BoxId, x.Id, x.Slot)).Count(),
            units.SelectMany(u => u.Scans).DistinctBy(s => s.Id).Count(),
            units.SelectMany(u => u.Winners).Where(w => w.Eligible).DistinctBy(w => w.Id).Count(),
            units.Where(u => u.Scans.Count != 0 && u.Winners.Any(w => w.Eligible)).DistinctBy(u => u.Id).Count());
    }
}
