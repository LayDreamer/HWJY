#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using HWJY.Data;
using HWJY.Data.Contracts;
using Xunit;

namespace ZhonTai.Admin.Tests.G1;

public sealed partial class LabTests
{
    private long Revision()
    {
        using var db = data.Main();
        return Projector.Revision(db);
    }
    private ChangeInput Input(string action)
    {
        var first = query.Products(Product, null, null, null, null, 1, 100).Items.First(p => p.Deleted == "0");
        var second = query.Products(Activity, null, null, null, null, 1, 10).Items.Single();
        return new(Revision().ToString(), action, first.SourceKey, second.SourceKey, "G1-TEST", "本机联验商品", "G1-02 Lab 明确测试映射");
    }
    private Revision Change(ChangeInput input, bool drain = true)
    {
        var result = new MappingService(data, actor).Change(input, Guid.NewGuid());
        if (drain) governance.Drain();
        return result;
    }

    [LabFact]
    public void T37_T38_T39_T40_T41_ExplicitOnlyBidirectionalAndReversible()
    {
        var first = published.Current(Product)!;
        var second = published.Current(Activity)!;
        Assert.NotEqual(first.Rows("Product")[0].ObjectId, second.Rows("Product").Single().ObjectId);
        Assert.NotEqual(first.Inputs["Product"], second.Inputs["Product"]);
        if (query.Trace(new()).Items.Single().UnifiedId != null) Change(Input("unbind"));
        var independent = query.Trace(new());
        Assert.Equal(Baseline, independent.Summary);
        Assert.Null(independent.Items.Single().UnifiedId);
        Assert.Equal(0, query.Products(Product, null, null, true, null, 1, 10).Total);
        Assert.Equal(293, query.Products(Product, null, null, null, null, 1, 10).Total);
        Assert.Equal(1, query.Products(Activity, null, null, null, null, 1, 10).Total);
        var input = Input("bind");
        var mapping = new MappingService(data, actor);
        var request = Guid.NewGuid();
        var current = mapping.Change(input, request);
        Assert.Equal(current, mapping.Change(input, request));
        Assert.Equal("G1.Conflict", Assert.Throws<InvalidOperationException>(() => mapping.Change(input with { Basis = "新依据" }, request)).Message);
        governance.Drain();
        var detail = query.Detail(current.ProductId);
        Assert.Equal(2, detail.Sources.Count);
        Assert.All(detail.Sources, p => Assert.Equal(current.ProductId, query.Product(p.Source, p.SourceId, null).Product.UnifiedId));
        Assert.Equal(2, detail.History.Count(m => m.Until == null));
        Assert.Equal(1, query.Products(Product, null, null, true, null, 1, 10).Total);
        Assert.Equal(293, query.Products(Product, null, null, null, null, 1, 10).Total);
        var line = Assert.Single(detail.Outbound);
        Assert.True(line.UnifiedId == current.ProductId && line.Activity == "15" && line.Quantity == 4 && line.Units.Count == 4);
        var removed = Change(Input("unbind"));
        Assert.Empty(query.Detail(current.ProductId).Sources);
        Assert.Empty(query.Detail(current.ProductId).Outbound);
        Assert.Null(query.Trace(new()).Items.Single().UnifiedId);
        Assert.Equal(first.Round, published.Current(Product)!.Round);
        Assert.Equal(second.Round, published.Current(Activity)!.Round);
        var restored = Change(Input("bind"));
        log.WriteLine("T37-T41 isolated 293+1, sources 0 -> 2 -> 0 -> 2, mapped V{0}, removed V{1}, restored V{2}; raw rounds unchanged",
            current.Version, removed.Version, restored.Version);
    }

    [LabFact]
    public async Task T42_T43_T44_FirstBindingRaceReassignmentOverlapAndBoundary()
    {
        // Use new source identities in both lab copies: the pair has never had a mapping.
        using var src1 = Source(Product);
        using var src2 = Source(Activity);
        var marker = "G1PAIR-" + Guid.NewGuid().ToString("N");
        long Insert(Sql db, string alias)
        {
            var id = FreshId(db, alias, "Product");
            db.Write("INSERT INTO Product(id,company_id,name,pcode,time) VALUES(@p2,@p0,'Lab-pair',@p1,UTC_TIMESTAMP())",
                target.Source(alias).Company, marker, id);
            return id;
        }
        long left = 0, right = 0;
        ChangeInput? current = null;
        try
        {
            left = Insert(src1, Product);
            right = Insert(src2, Activity);
            await Publish(Product);
            await Publish(Activity);
            var row = published.Current(Product)!.Rows("Product").Single(r => r.SourceId == left.ToString());
            var other = published.Current(Activity)!.Rows("Product").Single(r => r.SourceId == right.ToString());
            using var db = data.Main();
            Assert.Equal(0, db.Number("SELECT COUNT(*) FROM mdm_product_mapping WHERE (source_object_id=@p0 AND source_key=@p1) OR (source_object_id=@p2 AND source_key=@p3)", row.ObjectId, row.Key, other.ObjectId, other.Key));
            async Task<Revision> Race(ChangeInput input)
            {
                var map = new MappingService(data, actor);
                var start = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                async Task<Revision?> Bind()
                {
                    await start.Task;
                    try { return map.Change(input, Guid.NewGuid()); }
                    catch (InvalidOperationException e) when (e.Message == "G1.Stale") { return null; }
                }
                var contenders = new[] { Task.Run(Bind), Task.Run(Bind) };
                start.SetResult(true);
                var results = await Task.WhenAll(contenders);
                var success = Assert.Single(results, r => r != null)!;
                Assert.Single(results, r => r == null);
                Assert.Equal(2, db.Number("SELECT COUNT(*) FROM mdm_product_mapping WHERE mapping_version=@p0 AND valid_to IS NULL", success.Version));
                return success;
            }
            var first = new ChangeInput(Revision().ToString(), "bind", row.Key, other.Key, "G1-LAB-A", "并发测试甲", "G1-02 Lab 新键首绑");
            var a = await Race(first);
            current = first;
            var reassigned = first with { ExpectedRevision = a.Version, Code = "G1-LAB-B", Name = "并发测试乙", Basis = "G1-02 Lab 并发改绑" };
            var b = await Race(reassigned);
            current = reassigned;
            Assert.NotEqual(a.ProductId, b.ProductId);
            Assert.Equal(2, db.Number("""
                SELECT COUNT(*) FROM mdm_product_mapping m JOIN mdm_mapping_revision r ON r.id=@p0
                WHERE m.mapping_version=@p1 AND m.valid_to=r.effective_at
                """, b.Version, a.Version));
            long AtBoundary() => db.Number("""
                SELECT COUNT(*) FROM mdm_product_mapping m JOIN mdm_mapping_revision r ON r.id=@p0
                WHERE m.source_object_id=@p1 AND m.source_key=@p2 AND m.valid_from<=r.effective_at
                  AND (m.valid_to IS NULL OR r.effective_at<m.valid_to)
                """, b.Version, row.ObjectId, row.Key);
            Assert.Equal(1, AtBoundary());
            Assert.Equal(long.Parse(b.ProductId), db.Number("""
                SELECT m.product_id FROM mdm_product_mapping m JOIN mdm_mapping_revision r ON r.id=@p0
                WHERE m.source_object_id=@p1 AND m.source_key=@p2 AND m.valid_from<=r.effective_at
                  AND (m.valid_to IS NULL OR r.effective_at<m.valid_to)
                """, b.Version, row.ObjectId, row.Key));
            var error = Assert.Throws<InvalidOperationException>(() => data.Transact<bool>(sql =>
            {
                Assert.Equal(1, sql.Write("UPDATE mdm_product_mapping SET valid_to=valid_to+INTERVAL 1 MICROSECOND WHERE mapping_version=@p0 AND source_object_id=@p1", a.Version, row.ObjectId));
                MappingService.ValidateInterval(sql, row, DateTime.UtcNow.AddDays(1));
                throw new InvalidOperationException("Overlap was accepted");
            }));
            Assert.Equal("G1.Overlap", error.Message);
            Assert.Equal(1, AtBoundary());
            log.WriteLine("T42-T44 new keys, simultaneous binds 1/2, rebinds 1/2, V{0}->V{1}; 1us historical overlap rolled back, boundary selects one new target", a.Version, b.Version);
        }
        finally
        {
            if (current != null) Change(current with { ExpectedRevision = Revision().ToString(), Action = "unbind" });
            if (left != 0) src1.Write("DELETE FROM Product WHERE id=@p0 AND pcode=@p1", left, marker);
            if (right != 0) src2.Write("DELETE FROM Product WHERE id=@p0 AND pcode=@p1", right, marker);
            await Publish(Product);
            await Publish(Activity);
        }
    }
}
