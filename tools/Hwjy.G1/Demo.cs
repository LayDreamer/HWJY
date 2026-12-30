using HWJY.Data;
using HWJY.Data.Contracts;

internal sealed class Demo(LocalData data)
{
    private Actor Operator()
    {
        using var db = data.Main();
        return new(db.Number("SELECT Id FROM base_user WHERE UserName='operator'"), 0, data.Settings.Org);
    }
    public void Map(bool bind)
    {
        var actor = Operator();
        var query = new Queries(data, actor);
        var first = query.Products("product", null, null, null, null, 1, 100).Items.First(p => p.Deleted == "0");
        var second = query.Products("activity", null, null, null, null, 1, 100).Items.Single();
        using var db = data.Main();
        var revision = Projector.Revision(db);
        if (first.UnifiedId != second.UnifiedId) throw new InvalidOperationException("G1.ExistingMapping");
        if (bind == (first.UnifiedId != null))
        {
            Console.WriteLine($"Already in requested state, revision={revision}");
        }
        else
        {
            var input = new ChangeInput(revision.ToString(), bind ? "bind" : "unbind", first.SourceKey, second.SourceKey,
                "G1-TEST", "本机联验商品", "G1-02 明确授权的本机演示，独立样本仅作技术关联");
            var result = new MappingService(data, actor).Change(input, Guid.NewGuid());
            Console.WriteLine($"Mapping action={input.Action} revision={result.Version} unified={result.ProductId}");
        }
        new Projector(data).Drain();
    }

    public void Verify()
    {
        using (var ods = data.Ods())
        using (var main = data.Main())
        {
            // Compare the five identity columns and the frozen inputs, without a cross-database transaction.
            const string keys = "projector_id,scope_version_id,projector_version,mapping_version,subject_key,CAST(inputs AS CHAR)";
            var order = " ORDER BY projector_id,scope_version_id,projector_version,mapping_version,subject_key";
            static string Key(MySqlConnector.MySqlDataReader r) => string.Join("/", Enumerable.Range(0, 6).Select(i => r.GetValue(i).ToString()));
            var work = ods.Read("SELECT " + keys + " FROM int_projection_work WHERE confirmed_at IS NOT NULL" + order, Key);
            var applied = main.Read("SELECT " + keys + " FROM std_projection_applied" + order, Key);
            if (work.Count == 0 || !work.SequenceEqual(applied)) throw new InvalidDataException("G1.ProjectionKeys");
            Console.WriteLine($"Five-column confirmed work and applied keys + frozen inputs equal, records={work.Count}");
        }
        var q = new Queries(data, Operator());
        List<ProductRow> products = [];
        for (var page = 1; ; page++)
        {
            var part = q.Products("product", null, null, null, null, page, 100);
            products.AddRange(part.Items);
            if (products.Count >= part.Total || part.Items.Count == 0) break;
        }
        int Count(Func<ProductRow, bool> test) => products.Count(test);
        var names = products.GroupBy(x => x.Name).Where(g => g.Count() > 1).ToList();
        var similar = products.GroupBy(x => (x.Name, x.Rate, x.Pure)).Where(g => g.Count() > 1).ToList();
        int[] counts = [products.Count,products.DistinctBy(x=>x.SourceId).Count(),products.DistinctBy(x=>x.Code).Count(),
            products.DistinctBy(x=>x.Name).Count(),Count(x=>x.Deleted=="0"),Count(x=>x.Deleted=="1"),Count(x=>x.Checked=="1"),
            Count(x=>x.Category=="0"),products.DistinctBy(x=>x.Updated).Count(),Count(x=>string.CompareOrdinal(x.Updated,"2023-01-15")<0),
            Count(x=>x.Code!.StartsWith('0')),Count(x=>x.Code!.EndsWith('.')),Count(x=>x.Spec==null),Count(x=>x.Spec==""),
            Count(x=>x.PackLevel==null),Count(x=>x.PackLevel==""),names.Count,names.Sum(g=>g.Count()),
            names.Count(g=>g.DistinctBy(p=>p.Rate).Count()>1),similar.Count,similar.Sum(g=>g.Count())];
        Console.WriteLine($"API query layer: {string.Join('/', counts)} time={products.Min(p => p.Updated)}..{products.Max(p => p.Updated)}");
        if (!counts.SequenceEqual([293, 293, 293, 222, 290, 3, 11, 60, 162, 200, 97, 1, 183, 110, 183, 110, 57, 128, 53, 3, 6]) ||
            products.Min(p => p.Updated) != "2019-08-02 11:59:37" || products.Max(p => p.Updated) != "2026-10-15 10:48:35")
            throw new InvalidDataException("G1.Products");
        var source = new PublishedReader(data);
        foreach (var alias in new[] { "product", "activity" })
        {
            var pub = source.Current(alias)!;
            foreach (var entry in pub.Tables)
                Console.WriteLine($"Restored {alias}/{entry.Key} version={pub.Inputs[entry.Key]} count={entry.Value.Count}");
            if (alias != "product") continue;
            var restored = pub.Rows("Product").ToDictionary(r => r.Id.ToString());
            if (restored.Count != products.Count) throw new InvalidDataException("G1.Restored");
            foreach (var row in products)
            {
                var input = restored[row.Observation];
                string?[] values = [row.SourceId, row.Company, row.Category, row.Name, row.Code, row.Updated,
                    row.Spec, row.PackLevel, row.Rate, row.Pure, row.Deleted, null, row.Checked];
                string[] fields = ["id", "company_id", "catgory_id", "name", "pcode", "time",
                    "spec", "pack_level", "pack_rate", "pure", "delete", "product_id", "is_checked"];
                if (input.Version.ToString() != row.Version || input.Key != row.SourceKey ||
                    !fields.SequenceEqual(input.Fields) || !fields.Select(input.Field).SequenceEqual(values))
                    throw new InvalidDataException("G1.QueryMismatch");
            }
            var example = products.First();
            if (q.Raw("product", example.Version, example.Observation).Single(f => f.Name == "product_id").State != "SQL NULL")
                throw new InvalidDataException("G1.Null");
            var rates = products.GroupBy(p => p.Rate).Select(g => g.Count()).OrderDescending().ToArray();
            if (rates.Length != 10 || !rates.Take(3).SequenceEqual([125, 70, 62]) ||
                Count(p => p.Warnings.Contains("无有效分类")) != 60 || Count(p => p.Warnings.Contains("分类待核")) != 233)
                throw new InvalidDataException("G1.Categories");
            Console.WriteLine($"Published and query: {restored.Count} rows, 12 listed fields + product_id NULL in all typed rows, raw sample SQL NULL. Rate groups={rates.Length} top={string.Join('/', rates.Take(3))} categories=60/233");
        }
        var a = q.Trace(new());
        var expected = new TraceSummary(1, 1, 1, 1, 4, 1, 4, 4, 2, 2, 2);
        var line = a.Items.Single();
        var hits = line.Units.Where(u => u.Scans.Any(s => s.Win == "1" && s.Activity == line.Activity && s.Product == line.Product)
            && u.Winners.Any(w => w.Eligible && w.PrizeType == "2" && w.Status == "2" && w.Deleted == "0")).Select(u => u.Position);
        Console.WriteLine($"Trace {a.Summary} matched={string.Join('/', hits)}");
        if (a.Summary != expected || !hits.SequenceEqual(["U03", "U04"]) || line.LineTime != null || line.Activity != "15" || line.Sheet != "950001")
            throw new InvalidDataException("G1.Trace");
        var mapped = products.Where(p => p.UnifiedId != null).ToList();
        if (mapped.Count != 0 && (mapped.Count != 1 || line.UnifiedId != mapped.Single().UnifiedId ||
            q.Detail(line.UnifiedId!).Sources.Count != 2 || q.Detail(line.UnifiedId!).Outbound.Count != 1))
            throw new InvalidDataException("G1.Mapping");
        if (mapped.Count == 0 && line.UnifiedId != null) throw new InvalidDataException("G1.Link");
        Console.WriteLine($"PASS product mappings={mapped.Count} sources={(line.UnifiedId == null ? 0 : 2)}");
    }
}
