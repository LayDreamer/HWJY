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
    private static string IssueSnapshot(Sql db, string id) => db.Read("""
        SELECT CONCAT_WS('|',state,owner_id,handled_by,reviewer_id,resolution_code,evidence_ref,
          handled_at,resolved_at,handle_key,review_key,review_ref) FROM dq_issue WHERE id=@p0
        """, r => r.GetString(0), id).Single();

    [LabFact]
    public async Task R2_WithdrawBeforeUnbindAndReplay()
    {
        var service = new MappingService(data, actor);
        var bind = Input("bind");
        var first = Guid.NewGuid();
        var version = service.Change(bind, first);
        governance.Drain();
        var unbind = Input("unbind");
        var second = Guid.NewGuid();
        var row = published.Current(Product)!.Rows("Product").Single(x => x.Key == bind.ProductKey);
        var company = target.Source(Product).Company;
        using var src = Source(Product);
        Revision? removed = null;
        try
        {
            Assert.Equal(1, src.Write("UPDATE Product SET company_id=@p0 WHERE id=@p1 AND company_id=@p2", company+1, row.SourceId, company));
            await Publish(Product);
            Assert.DoesNotContain(published.Current(Product)!.Rows("Product"), x => x.Key == bind.ProductKey);
            Assert.Equal(version, service.Change(bind, first));
            Assert.Equal("G1.Missing", Assert.Throws<InvalidOperationException>(() =>
                service.Change(bind with { ExpectedRevision = version.Version }, Guid.NewGuid())).Message);
            Assert.Equal(2, query.Detail(version.ProductId).History.Count(m => m.Until == null));
            removed = service.Change(unbind, second);
            Assert.Equal(removed, service.Change(unbind, second));
            Assert.DoesNotContain(query.Detail(version.ProductId).History, m => m.Until == null);
            Assert.Equal("G1.Conflict", Assert.Throws<InvalidOperationException>(() =>
                service.Change(unbind with { Code = "G1-OTHER" }, second)).Message);
        }
        finally
        {
            Assert.Equal(1, src.Write("UPDATE Product SET company_id=@p0 WHERE id=@p1 AND company_id=@p2", company, row.SourceId, company+1));
            await Publish(Product);
            Change(Input("bind"));
        }
        Assert.Equal(293, query.Products(Product,null,null,null,null,1,10).Total);
        Assert.Equal(removed, service.Change(unbind, second));
        Assert.Equal(version, service.Change(bind, first));
        Assert.Equal(2, query.Detail(version.ProductId).Sources.Count);
    }

    [LabFact]
    public async Task R2_ConcurrentSameKeyPartialPairAndRevocation()
    {
        var service = new MappingService(data, actor);
        var key = Guid.NewGuid();
        var bind = Input("bind");
        var both = await Task.WhenAll(Enumerable.Range(0,2).Select(_ => Task.Run(() => service.Change(bind, key))));
        Assert.Equal(both[0], both[1]);
        using var db = Main();
        Assert.Equal(1, db.Number("SELECT COUNT(*) FROM mdm_mapping_revision WHERE request_key=@p0",key.ToString("D")));
        var changed = bind with { ProductKey = query.Products(Product,null,null,false,null,1,100).Items.First(x => x.Deleted=="0").SourceKey,
            ExpectedRevision = both[0].Version };
        Assert.Equal("G1.Conflict", Assert.Throws<InvalidOperationException>(() => service.Change(changed,key)).Message);
        Assert.Equal("G1.Pair", Assert.Throws<InvalidOperationException>(() => service.Change(changed,Guid.NewGuid())).Message);
        Assert.Equal("G1.Pair", Assert.Throws<InvalidOperationException>(() => service.Change(changed with { Code="G1-OTHER" },Guid.NewGuid())).Message);
        CheckRevoked(db, () => {
            Assert.Throws<UnauthorizedAccessException>(() => service.Change(bind,key));
            Assert.Throws<UnauthorizedAccessException>(() => service.Change(changed,Guid.NewGuid()));
        });
        Assert.Equal(both[0].Version,Revision().ToString());
        Assert.Equal(2,query.Detail(both[0].ProductId).History.Count(m => m.Until == null));
    }

    private static void CheckRevoked(Sql db, Action verify)
    {
        const string scope = "UPDATE base_permission SET Enabled=@p0 WHERE Code='api:admin:nanda:product-scope' AND Enabled=@p1";
        Assert.Equal(1, db.Write(scope,0,1));
        try { verify(); }
        finally { Assert.Equal(1, db.Write(scope,1,0)); }
    }

    [LabFact]
    public void R2_CommittedWhenWorkTableUnavailable()
    {
        var map = new MappingService(data, actor);
        var request = Guid.NewGuid();
        var command = Input("bind");
        using var ods = Ods();
        using var main = Main();
        Revision committed;
        ods.Write("RENAME TABLE int_projection_work TO r2_work_offline");
        try
        {
            committed = map.Change(command,request);
            Assert.True(committed.RecoveryPending);
            Assert.Equal(Revision().ToString(),committed.Version);
            Assert.Equal(committed,map.Change(command,request));
        }
        finally { ods.Write("RENAME TABLE r2_work_offline TO int_projection_work"); }
        Assert.Equal(committed with { RecoveryPending = false }, map.Change(command,request));
        Assert.True(governance.Drain() >= 2);
        Assert.Equal(0,governance.Drain());
        Assert.Equal(1,main.Number("SELECT COUNT(*) FROM mdm_mapping_revision WHERE request_key=@p0",request.ToString("D")));
        foreach (string alias in new[]{ Product, Activity })
        {
            var round=published.Current(alias)!.Round;
            const string key=" WHERE projector_id=@p0 AND scope_version_id=@p1 AND mapping_version=@p2 AND projector_version=1 AND subject_key='FULL'";
            Assert.Equal(1,ods.Number("SELECT COUNT(*) FROM int_projection_work"+key+" AND state='Done'",alias,round,committed.Version));
            Assert.Equal(1,main.Number("SELECT COUNT(*) FROM std_projection_applied"+key+" AND visible=1",alias,round,committed.Version));
        }
    }

    [LabFact]
    public async Task R2_IssueScopeRefusesThirdUnknownAndMixedVersions()
    {
        var version = await Publish(Product);
        var issue = query.Issues(Product,version.ToString(),1,10).Items.First();
        using var db = Main();
        var command = new AuditInput(issue.Id,"handle","本机核查");
        var service = new MappingService(data,actor);
        var state = IssueSnapshot(db,issue.Id);
        foreach (var objectId in new[] { target.Source(Synthetic).Objects.First().Id, long.MaxValue,
            target.Source(Activity).Objects.First().Id })
        {
            Assert.Equal(1,db.Write("UPDATE dq_issue SET source_object_id=@p0 WHERE id=@p1",objectId,issue.Id));
            try
            {
                Assert.Throws<UnauthorizedAccessException>(() => service.Resolve(command,Guid.NewGuid()));
                Assert.Throws<InvalidOperationException>(() => query.Issue(Product,issue.Id));
                Assert.Throws<InvalidOperationException>(() => query.Issue(Activity,issue.Id));
                Assert.Equal(state,IssueSnapshot(db,issue.Id));
            }
            finally { db.Write("UPDATE dq_issue SET source_object_id=@p0 WHERE id=@p1",issue.ObjectId,issue.Id); }
        }
        foreach (var other in new[]{actor with { Org = actor.Org+1 }, actor with { Subject = 1 },actor with { User = 726122800002004L }})
        {
            Assert.Throws<UnauthorizedAccessException>(() => new MappingService(data,other).Resolve(command, Guid.NewGuid()));
            Assert.Throws<UnauthorizedAccessException>(() => new Queries(data,other).Issue(Product,issue.Id));
            Assert.Equal(state,IssueSnapshot(db,issue.Id));
        }
    }

    [LabFact]
    public async Task R2_IssueConcurrencyAndRevokedReplay()
    {
        var version = await Publish(Product);
        var issues = query.Issues(Product,version.ToString(),1,10).Items;
        var id=issues.First().Id;
        var other=issues.Last().Id;
        Assert.NotEqual(id,other);
        using var db=Main();
        var handle=new AuditInput(id,"handle","办理依据");
        var map=new MappingService(data,actor);
        var rev=new MappingService(data,actor with { User=726122800002002L });
        var otherBefore=IssueSnapshot(db,other);
        Guid? Attempt(Guid k)
        {
            try { Assert.Equal(id,map.Resolve(handle,k)); return k; }
            catch (InvalidOperationException ex) when (ex.Message=="G1.Stale") { return null; }
        }
        var attempts=await Task.WhenAll(Enumerable.Range(0,2).Select(_ => Task.Run(()=>Attempt(Guid.NewGuid()))));
        var key=Assert.Single(attempts,x=>x!=null)!.Value;
        var before=IssueSnapshot(db,id);
        Assert.Equal("G1.Conflict",Assert.Throws<InvalidOperationException>(()=>map.Resolve(handle with { Id=other },key)).Message);
        var review=handle with { Action="review",Evidence="复核依据" };
        Assert.Equal("G1.Stale",Assert.Throws<InvalidOperationException>(()=>map.Resolve(review,Guid.NewGuid())).Message);
        CheckRevoked(db, () => {
            Assert.Throws<UnauthorizedAccessException>(()=>map.Resolve(handle,key));
            Assert.Throws<UnauthorizedAccessException>(()=>map.Resolve(handle with { Id=other },Guid.NewGuid()));
            Assert.Throws<UnauthorizedAccessException>(()=>rev.Resolve(review,Guid.NewGuid()));
            Assert.Throws<UnauthorizedAccessException>(()=>query.Issue(Product,id));
        });
        Assert.Equal(before,IssueSnapshot(db,id));
        Assert.Equal(otherBefore,IssueSnapshot(db,other));
        var reviewKey=Guid.NewGuid();
        var results=await Task.WhenAll(Enumerable.Range(0,2).Select(_=>Task.Run(()=>rev.Resolve(review,reviewKey))));
        Assert.All(results,x=>Assert.Equal(id,x));
        var final=IssueSnapshot(db,id);
        Assert.StartsWith("Reviewed|",final);
        CheckRevoked(db,()=>Assert.Throws<UnauthorizedAccessException>(()=>rev.Resolve(review,reviewKey)));
        Assert.Equal(final,IssueSnapshot(db,id));
    }
}
