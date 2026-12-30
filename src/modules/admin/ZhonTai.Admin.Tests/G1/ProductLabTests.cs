#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HWJY.Data;
using HWJY.Data.Contracts;
using Xunit;

namespace ZhonTai.Admin.Tests.G1;

public sealed partial class LabTests
{
    private async Task CompareSource(Publication pub)
    {
        await using var source = await Snapshot(pub.Alias);
        foreach (var table in target.Source(pub.Alias).Objects)
        {
            var (_, count) = await source.Inspect(table, default);
            var restored = pub.Rows(table.Name);
            int index = 0;
            await foreach (var batch in source.Read(table, default))
                foreach (var payload in batch.Rows)
                {
                    Assert.True(index < restored.Count && string.Equals(payload, restored[index].Payload, StringComparison.Ordinal),
                        $"Typed payload mismatch in {table.Name} at row {index}");
                    index++;
                }
            Assert.Equal(count, index);
            Assert.Equal(index, restored.Count);
            log.WriteLine("source {0}/{1} scopeVersion={2} mysql={3} read={4} restored={5} difference=0", pub.Alias, table.Name, pub.Inputs[table.Name], count, index, restored.Count);
        }
        await source.Verify(default);
    }

    [LabFact]
    public async Task T14_T15_T16_SameTimestampChangesLogicalDeleteAndObservedAbsence()
    {
        using var src = Source(Product);
        var code = "G1LAB-" + Guid.NewGuid().ToString("N");
        var company = target.Source(Product).Company;
        var id = FreshId(src, Product, "Product");
        Assert.Equal(1, src.Write("""
            INSERT INTO Product(id,company_id,name,pcode,time,`delete`,is_checked)
            VALUES(@p2,@p0,'LAB-new',@p1,'2018-01-01 00:00:00',0,0)
            """, company, code, id));
        long added, changed, deleted;
        try
        {
            added = await Publish(Product);
            var initial = query.Product(Product, id.ToString(), added.ToString()).Product;
            Assert.Equal("LAB-new", initial.Name);
            Assert.Equal(1, query.Run(Product, added.ToString()).Run.Added);
            await using (var snapshot = await Snapshot(Product))
            {
                var table = target.Source(Product).Objects.Single();
                var (_, count) = await snapshot.Inspect(table, default);
                Assert.Equal(294, count);
                Assert.Equal(1, src.Write("UPDATE Product SET name='LAB-changed',is_checked=1 WHERE id=@p0 AND pcode=@p1", id, code));
                var stableRows = 0;
                await foreach (var batch in snapshot.Read(table, default))
                    stableRows += batch.Rows.Count(row => row.Contains(code) && row.Contains("LAB-new"));
                Assert.Equal(1, stableRows);
                await snapshot.Verify(default);
                log.WriteLine("T15 concurrent committed change remained invisible in previous RR snapshot, visible to new collection");
            }
            changed = await Publish(Product);
            var current = query.Product(Product, id.ToString(), changed.ToString()).Product;
            Assert.Equal("LAB-changed", current.Name);
            Assert.Equal("1", current.Checked);
            Assert.Equal(initial.Updated, current.Updated);
            Assert.NotEqual(initial.Observation, current.Observation);
            Assert.Equal(1, query.Run(Product, changed.ToString()).Run.Changed);
            Assert.Equal(1, src.Write("UPDATE Product SET `delete`=1 WHERE id=@p0 AND pcode=@p1", id, code));
            deleted = await Publish(Product);
            var flagged = query.Product(Product, id.ToString(), null).Product;
            Assert.Equal("1", flagged.Deleted);
            Assert.Contains("来源标删", flagged.Warnings);
            Assert.Null(flagged.UnifiedId);
            Assert.Equal(294, query.Products(Product, null, null, null, null, 1, 1).Total);
        }
        finally
        {
            // Only remove the synthetic row inserted by this invocation, never a pre-existing sample.
            Assert.Equal(1, src.Write("DELETE FROM Product WHERE id=@p0 AND pcode=@p1 AND company_id=@p2", id, code, company));
        }
        var absent = await Publish(Product);
        Assert.Equal(1, query.Run(Product, absent.ToString()).Run.Absent);
        Assert.Equal(293, query.Products(Product, null, null, null, null, 1, 1).Total);
        Assert.Equal("LAB-new", query.Product(Product, id.ToString(), added.ToString()).Product.Name);
        Assert.Equal("1", query.Product(Product, id.ToString(), deleted.ToString()).Product.Deleted);
        using var db = Ods();
        Assert.Equal(1, db.Number("SELECT COUNT(*) FROM ods_observation WHERE scope_version_id=@p0 AND change_kind='AbsentObserved' AND typed_payload IS NULL", absent));
        var stable = await Publish(Product);
        Assert.Equal(0, query.Run(Product, stable.ToString()).Run.Absent);
        log.WriteLine("T14-T16 synthetic row only: addition {0}, same-time change {1}, flag {2}, absence {3}, no duplicate {4}", added, changed, deleted, absent, stable);
    }

    [LabFact]
    public async Task T09_T17_T18_T19_T20_OriginalValuesAndThreeDistinctCollisions()
    {
        var pub = published.Current(Product)!;
        await CompareSource(pub);
        var items = Enumerable.Range(1, 3).SelectMany(page => query.Products(Product, null, null, null, null, page, 100).Items).ToList();
        Assert.Equal(293, items.Count);
        Assert.Equal(293, items.Select(i => i.SourceKey).Distinct().Count());
        Assert.Equal(293, items.Select(i => i.Code).Distinct().Count());
        Assert.Equal(222, items.Select(i => i.Name).Distinct().Count());
        Assert.Equal(97, items.Count(i => i.Code!.StartsWith('0')));
        var sentinel = items.Single(i => i.Code!.EndsWith('.'));
        static string Unsafe(string? value) => value!.TrimStart('0').TrimEnd('.');
        var collision = items.Where(i => Unsafe(i.Code) == Unsafe(sentinel.Code)).ToList();
        Assert.Equal(3, collision.Count);
        foreach (var row in collision)
        {
            var matching = query.Products(Product, row.Code, null, null, null, 1, 100).Items.Where(p => p.Code == row.Code);
            Assert.Equal(row.SourceKey, Assert.Single(matching).SourceKey);
            var fields = query.Raw(Product, row.Version, row.Observation);
            Assert.True(fields.Single(f => f.Name == "pcode").Value == row.Code);
        }
        var rows = pub.Rows("Product");
        Assert.All(rows, r =>
        {
            Assert.Equal(13, r.Fields.Length);
            Assert.True(r.Fields.Contains("product_id") && r.Field("product_id") == null);
            Assert.StartsWith("int(", r.Type("id"));
            Assert.StartsWith("varchar(", r.Type("pcode"));
            Assert.Equal("datetime", r.Type("time"));
            Assert.NotEqual(r.ObservedAt, r.SourceTime);
        });
        foreach (var field in new[] { "spec", "pack_level" })
        {
            Assert.Equal(183, rows.Count(r => r.Field(field) == null));
            Assert.Equal(110, rows.Count(r => r.Field(field) == ""));
        }
        var groups = items.GroupBy(r => r.Name).Where(g => g.Count() > 1).ToList();
        Assert.Equal(57, groups.Count);
        Assert.Equal(128, groups.Sum(g => g.Count()));
        Assert.Equal(53, groups.Count(g => g.Select(p => p.Rate).Distinct().Count() > 1));
        Assert.All(groups.SelectMany(g => g), p => Assert.Contains("名称重复", p.Warnings));
        Assert.True(items.Count(i => i.UnifiedId != null) <= 1);
        Assert.Equal(60, items.Count(i => i.Warnings.Contains("无有效分类")));
        Assert.Equal(233, items.Count(i => i.Warnings.Contains("分类待核")));
        var sample = rows.First(p => p.Field("catgory_id") != "0");
        var company = sample.Field("company_id")!;
        var category = sample.Field("catgory_id")!;
        HashSet<(string, string)> version1 = [("other", category)];
        HashSet<(string, string)> version2 = [.. version1, (company, category)];
        Assert.Contains("分类失配", Quality.Labels(rows, version1)[sample.Id]);
        Assert.Contains("分类匹配", Quality.Labels(rows, version2)[sample.Id]);
        Assert.Contains("分类失配", Quality.Labels(rows, version1)[sample.Id]);
        log.WriteLine("T17-T20 colliding keys=3 independently queried, types/NULL/empty OK, 57 duplicate groups not merged, categories 60/233 + two fixture versions");
    }
}
