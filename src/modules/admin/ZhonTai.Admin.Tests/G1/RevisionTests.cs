#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using HWJY.Collector.Core;
using HWJY.Collector.Local;
using HWJY.Collector.Nanda;
using HWJY.Data;
using HWJY.Data.Contracts;
using Xunit;
using Xunit.Abstractions;

namespace ZhonTai.Admin.Tests.G1;

[Collection("G1 isolated lab"), Trait("G103","MySql")]
public sealed class RevisionTests(ITestOutputHelper log)
{
    private static Queries As(LocalData data,int role=1)=>new(data,new(726122800002000L+role,0,data.Settings.Org));

    private static string ApplyViewed(Queries q,MapCommand c)
    {
        var page=q.Browse(new(c.Source,c.Table,c.Round,c.Id,Field:"id"));
        return q.Maintain(c,Guid.NewGuid(),false,page.Stamp.Split('.')[0]+"."+page.Items.Single().Observation);
    }

    [LabFact]
    public async Task Data02RetryAndConcurrentCreationHaveOneOwner()
    {
        using var data=new LocalData(new LocalTarget());
        var q=As(data);
        var cmd=new TaskCommand("b_pack","periodic",null,94);
        var old=q.Dispatch(cmd,Guid.NewGuid(),false);
        data.Transact(db=>db.Write("UPDATE int_nd_task SET state='Failed' WHERE id=@p0 AND state='Queued'",old));
        var owners=await Task.WhenAll(Enumerable.Range(0,2).Select(_=>Task.Run(()=>{
            using var other=new LocalData(new LocalTarget());
            return As(other).Dispatch(cmd,Guid.NewGuid(),false);
        })));
        Assert.Equal(owners[0],owners[1]);
        Assert.NotEqual(old,owners[0]);
        q.Dispatch(new("b_pack","pause",owners[0]),Guid.NewGuid(),false);
        Assert.Equal(owners[0],q.Dispatch(cmd,Guid.NewGuid(),false));
        var retry=new TaskCommand("b_pack","retry",old);
        Assert.Throws<InvalidOperationException>(()=>q.Dispatch(retry,Guid.NewGuid(),false));
        q.Dispatch(new("b_pack","cancel",owners[0]),Guid.NewGuid(),false);
        Assert.Equal(old,q.Dispatch(retry,Guid.NewGuid(),false));
        Assert.Throws<InvalidOperationException>(()=>q.Dispatch(retry,Guid.NewGuid(),false));
        q.Dispatch(new("b_pack","cancel",old),Guid.NewGuid(),false);
    }

    [LabFact]
    public void Data02DifferentFiltersAndObservationsCannotSubstitute()
    {
        using var data=new LocalData(new LocalTarget());
        var q=As(data);
        var left=q.Browse(new("b_master","Product",Keyword:"1",Field:"id"));
        var right=q.Browse(new("b_master","Product",Keyword:"2",Field:"id"),true);
        Assert.Equal(1,left.Total);
        Assert.Equal(left.Total,right.Total);
        Assert.NotEqual(left.Stamp,right.Stamp);
        var cmd=new MapCommand("b_master","Product","2","CHECK-V","TEST-V",left.Round);
        Assert.Throws<InvalidOperationException>(()=>q.Maintain(cmd,Guid.NewGuid(),false));
        Assert.Throws<InvalidOperationException>(()=>q.Maintain(cmd,Guid.NewGuid(),false,
            left.Stamp.Split('.')[0]+"."+left.Items.Single().Observation));
        ProjectionAudit.Verify(data,"b_master",long.Parse(left.Round),()=>{});
    }

    [LabFact]
    public async Task MirrorReadsAllFortyWithoutFixtureColumn()
    {
        var target=new LocalTarget();
        using var data=new LocalData(target);
        var q=As(data);
        int objects=0,total=0;
        foreach(var profile in target.Settings.Sources.Where(p=>p.Company==8308))
        {
            var board=q.Board(new(profile.Alias));
            var pub=new PublishedReader(data).Current(profile.Alias)!;
            await using var snap=await NandaSnapshot.Open(target.Open(profile.Database,$"g1_{profile.Alias}_read"),profile,default,target.Roster);
            foreach(var obj in profile.Objects)
            {
                var result=await snap.Inspect(obj,default);
                var item=board.Objects.Single(x=>x.Table==obj.Name);
                Assert.Equal(result.Count,item.Rows);
                Assert.Equal(item.Rows,item.Staged);
                Assert.Equal(item.Rows,pub.Rows(obj.Name).Count);
                var page=q.Browse(new(profile.Alias,obj.Name,item.Round));
                Assert.Equal(item.Rows,page.Total);
                Assert.NotEmpty(page.Items);
                Assert.DoesNotContain(page.Items,x=>x.Fields.Contains("mock_scope"));
                Assert.All(pub.Rows(obj.Name),x=>{
                    Assert.DoesNotContain(x.SourceId,new[]{"9000","3100009000"});
                    if(obj.Scope!="task") Assert.Equal("8308",x.Field(obj.Scope));
                });
                log.WriteLine($"B{obj.Id-500:00} {obj.Name} source={result.Count} staged={item.Staged} published={item.Rows} queried={page.Total} round={item.Round}");
                objects++; total+=item.Rows;
            }
        }
        Assert.Equal(40,objects);
        Assert.Equal(259,total);
    }

    [LabFact]
    public void EqualKeysStayInSeparateCompaniesAndScopes()
    {
        using var data=new LocalData(new LocalTarget());
        var q=As(data);
        var a=q.Browse(new("master","Product"));
        var b=q.Browse(new("b_master","Product"));
        Assert.Equal("1",a.Items[0].Id);
        Assert.Equal("1",b.Items[0].Id);
        Assert.NotEqual(a.Items[0].Fields,b.Items[0].Fields);
        Assert.NotEqual(a.Round,b.Round);
        Assert.Throws<InvalidOperationException>(()=>q.Browse(new("b_master","Product",a.Round)));
        Assert.Throws<InvalidDataException>(()=>new PublishedReader(data).Restore("master",long.Parse(b.Round)));
        Assert.Throws<UnauthorizedAccessException>(()=>As(data,3).Board(new("b_master")));
        Assert.Throws<UnauthorizedAccessException>(()=>As(data,3).Board(new("flow")));
        Assert.Throws<UnauthorizedAccessException>(()=>As(data,4).Board(new("master")));
        Assert.Equal(2,As(data,3).Catalog().Count);
        using var db=data.Ods();
        Assert.Equal(80,db.Number("SELECT COUNT(DISTINCT scope_version_id) FROM int_checkpoint WHERE source_object_id BETWEEN 401 AND 440 OR source_object_id BETWEEN 501 AND 540"));
    }

    [LabFact]
    public void FrozenGraphHasTypedEdgesAndRejectsForeignRounds()
    {
        using var data=new LocalData(new LocalTarget());
        var q=As(data);
        var input=new PathInput("master","Product","1",Size:100);
        var result=q.Chain(input);
        List<EvidenceNode> all=[..result.Items];
        for(int page=2;all.Count<result.Total;page++) all.AddRange(q.Chain(input with{Page=page,Versions=result.Versions}).Items);
        foreach(var table in new[]{"Company","Catgory","PTask","CodeRelation","Line","SheetDetail","Sheet","Stock","StockItem","StockDetail",
            "Sails","Prize","RateDistPlan","SailsPolicy","SailsScanLog","Winner","wx_mch_pay_log","FailCodeRecords",
            "t_activity_exchange_record","t_activity_order","t_activity_order_item","Point","WriteOffItem"})
            Assert.True(all.Any(x=>x.Table==table),table);
        Assert.All(all,x=>Assert.Equal("7307",x.Company));
        Assert.Equal(6,result.Versions.Count);
        Assert.Equal(result.Items,q.Chain(input with{Versions=result.Versions}).Items);
        foreach(var key in new[]{("master","Distributer"),("flow","StockItem"),("flow","Sheet"),("pack","CodeRelation"),("campaign","Sails"),("flow","User"),("redeem","Point")})
            Assert.NotEmpty(q.Chain(new(key.Item1,key.Item2,"1")).Items);
        result.Versions["master"]=q.Browse(new("b_master","Product")).Round;
        Assert.Throws<InvalidOperationException>(()=>q.Chain(input with{Versions=result.Versions}));
        log.WriteLine($"Graph nodes={all.Count} multiple={all.Count(x=>x.Confidence=="多候选")}");
    }

    [LabFact]
    public void RebuildChecksVersionIdempotencyAndMappingLifecycle()
    {
        using var data=new LocalData(new LocalTarget());
        var q=As(data);
        var other=As(data,2);
        var original=q.Browse(new("master","Product")).Items[0].Mapping;
        var b=q.Browse(new("b_master","Product"));
        var input=new RebuildInput("b_master","Product",b.Round);
        var command=new MapCommand("b_master","Product","1","R1-AUDIT","TEST-R1-A",b.Round);
        string Apply(MapCommand c)
        {
            var id=ApplyViewed(q,c);
            var bound=c with{Application=id};
            Assert.Throws<UnauthorizedAccessException>(()=>q.Maintain(bound,Guid.NewGuid(),true));
            return other.Maintain(bound,Guid.NewGuid(),true);
        }
        string Submit(PreviewResult preview)
        {
            var key=Guid.NewGuid();
            var cmd=input with{Mapping=preview.Mapping,Preview=preview.Digest};
            var result=q.Rebuild(cmd,key);
            Assert.Equal(result,q.Rebuild(cmd,key));
            return result;
        }
        var removed=ApplyViewed(q,command);
        q.Maintain(command with{Application=removed,Decision="withdraw"},Guid.NewGuid(),false);
        var denied=ApplyViewed(q,command);
        other.Maintain(command with{Application=denied,Decision="reject"},Guid.NewGuid(),true);
        var version=Apply(command);
        Assert.Throws<InvalidOperationException>(()=>other.Maintain(command with{Application=denied},Guid.NewGuid(),true));
        var preview=q.Preview(input);
        Assert.Equal(version,preview.Mapping);
        Assert.Equal(b.Round,Submit(preview));
        Assert.Equal(6,q.Preview(input).Same);
        var projected=q.Browse(new("b_master","Product",b.Round,"1",Field:"id")).Items.Single();
        Assert.Equal(version,projected.Rebuilt);
        Assert.Equal("TEST-R1-A",projected.Mapping);
        Assert.Null(q.Browse(new("b_master","Product",b.Round,Historical:true)).Items[0].Rebuilt);
        Apply(command with{Target="TEST-R1-B"});
        Assert.Throws<InvalidOperationException>(()=>Submit(preview));
        var revised=q.Preview(input);
        Assert.Equal(1,revised.Changed);
        Assert.Contains("TEST-R1-A → TEST-R1-B",revised.Differences.Single());
        Submit(revised);
        Assert.Equal("TEST-R1-B",q.Browse(new("b_master","Product")).Items[0].Mapping);
        Assert.Equal(original,q.Browse(new("master","Product")).Items[0].Mapping);
        Apply(command with{Target=null});
        Submit(q.Preview(input));
        Assert.Null(q.Browse(new("b_master","Product")).Items[0].Mapping);
        Assert.Throws<UnauthorizedAccessException>(()=>As(data,3).Preview(input));
    }

    [LabFact]
    public async Task ReverseApprovalIsPerRowAndVersionsFollowEffect()
    {
        using var data=new LocalData(new LocalTarget());
        var q=As(data);
        var reviewer=As(data,2);
        var page=q.Browse(new("b_master","Product"));
        foreach(var stale in q.Board(new("b_master",Size:100)).Mappings.Items.Where(x=>x.Basis=="R2-PAIR" && x.Start==null && x.Disposition==null))
            q.Maintain(new("b_master","Product",stale.Row,stale.Basis,stale.Target,stale.Round,stale.Id,"withdraw"),Guid.NewGuid(),false);
        var a=new MapCommand("b_master","Product","3","R2-PAIR","TEST-R2-A",page.Round);
        var b=a with{Id="4",Target="TEST-R2-B"};
        a=a with{Application=ApplyViewed(q,a)};
        b=b with{Application=ApplyViewed(q,b)};
        var second=reviewer.Maintain(b,Guid.NewGuid(),true);
        var key=Guid.NewGuid();
        var first=reviewer.Maintain(a,key,true);
        Assert.True(long.Parse(first)>long.Parse(second));
        Assert.Equal(first,reviewer.Maintain(a,key,true));
        var current=q.Browse(new("b_master","Product"),true);
        Assert.NotEqual(page.Stamp,current.Stamp);
        var historical=q.Browse(new("b_master","Product",page.Round,Historical:true),true);
        Assert.Equal(page.Items.Single(x=>x.Id=="3").Mapping,historical.Items.Single(x=>x.Id=="3").Mapping);
        Assert.Equal(first,current.Items.Single(x=>x.Id=="3").Effective);
        Assert.NotEqual(first,current.Items.Single(x=>x.Id=="3").Rebuilt);
        Assert.Equal(a.Target,current.Items.Single(x=>x.Id=="3").Mapping);
        Assert.Equal(b.Target,current.Items.Single(x=>x.Id=="4").Mapping);
        var input=new RebuildInput("b_master","Product",page.Round);
        Assert.Equal(first,q.Preview(input).Mapping);
        Assert.Equal(second,q.Preview(input with{Mapping=second}).Mapping);
        var clear=a with{Target=null,Application=null};
        clear=clear with{Application=ApplyViewed(q,clear)};
        bool TryApprove()
        {
            try { reviewer.Maintain(clear,Guid.NewGuid(),true); return true; }
            catch(InvalidOperationException e) when(e.Message=="G1.Stale"){return false;}
        }
        Assert.Single(await Task.WhenAll(Task.Run(TryApprove),Task.Run(TryApprove)),x=>x);
        Assert.Null(q.Browse(new("b_master","Product")).Items.Single(x=>x.Id=="3").Mapping);
        var undo=b with{Target=null,Application=null};
        reviewer.Maintain(undo with{Application=ApplyViewed(q,undo)},Guid.NewGuid(),true);
    }

    [LabFact]
    public void RestrictAuthorizationsAndRejectUnregisteredKeys()
    {
        var target=new LocalTarget();
        using var data=new LocalData(target);
        var q=As(data);
        var board=q.Board(new("b_redeem"));
        var policy=new PolicyEdit(board.Policy.Revision,true,"R2-GUARD","t_activity_user","9000",true);
        Assert.Throws<UnauthorizedAccessException>(()=>q.Configure(board.Setting with{Policy=policy},Guid.NewGuid()));
        Assert.Equal(board.Setting.Version,q.Board(new("b_redeem")).Setting.Version);
        Assert.Throws<UnauthorizedAccessException>(()=>As(data,2).Dispatch(new("master","full"),Guid.NewGuid(),false));
        Assert.Throws<UnauthorizedAccessException>(()=>As(data,2).Configure(board.Setting,Guid.NewGuid()));
        Assert.Throws<UnauthorizedAccessException>(()=>As(data,4).Browse(new("master","Company")));
        var p=target.Source("b_redeem");
        var obj=p.Objects.Single(x=>x.Name=="t_activity_user");
        var keys=new ApprovedKeys(p.Alias,p.Instance,p.Company,p.Database,new(){[obj.Id]=[1,2]});
        Assert.Throws<InvalidDataException>(()=>keys.Allowed(p with{Instance="second"},obj));
        Assert.Throws<InvalidDataException>(()=>keys.Allowed(p with{Company=7307},obj));
        Assert.Throws<InvalidDataException>(()=>(keys with{Entries=new(){[obj.Id]=[1,1]}}).Allowed(p,obj));
    }

    [LabFact]
    public void ProvenanceIncludesMembershipRevisionAndFullFieldContract()
    {
        var env=new LocalTarget();
        var p=env.Source("b_redeem");
        var obj=p.Objects.Single(o=>o.Name=="t_activity_user");
        var original=new ApprovedKeys(p.Alias,p.Instance,p.Company,p.Database,new(){[obj.Id]=[1,2]});
        var basis=original.Bind(env,p,3);
        Assert.NotEqual(basis.Fingerprint,original.Bind(env,p,4).Fingerprint);
        Assert.NotEqual(basis.Fingerprint,(original with{Entries=new(){[obj.Id]=[1]}}).Bind(env,p,3).Fingerprint);
        Assert.NotEqual(basis.Fingerprint,(basis with{Page=3}).Fingerprint);
        Assert.NotEqual(basis.Fingerprint,(basis with{Objects=[obj]}).Fingerprint);
        Assert.NotEqual(basis.Fingerprint,(basis with{Objects=[..basis.Objects.Select(o=>o==obj?o with{Fields=["id"]}:o)]}).Fingerprint);
        var disabled=new RuntimeProfile(false,"NONE",1,"m","o","l",18888,"ND-",[],[]);
        Assert.Throws<InvalidDataException>(()=>new ConfiguredRuntime(disabled,false));
        Assert.Throws<InvalidDataException>(()=>new ConfiguredRuntime(disabled with{Enabled=true},false));
    }

    [LabFact]
    public void BaselineRetainsPredecessorProof()
    {
        PublishedReader.CheckChain([(9,7,5),(11,9,6)],9,11,7);
        Assert.Throws<InvalidDataException>(()=>PublishedReader.CheckChain([(9,7,5)],9,9,6));
        Assert.Throws<InvalidDataException>(()=>PublishedReader.CheckChain([(9,7,5),(11,9,7)],9,11,7));
        using var data=new LocalData(new LocalTarget());
        using var db=data.Ods();
        var version=db.Number("SELECT MIN(round_id) FROM int_run WHERE source_object_id=401 AND state='Published'");
        Assert.Equal(6,new PublishedReader(data).Restore("master",version).Rows("Product").Count);
    }

    [LabFact]
    public void PlanDedupAndBackfillValidation()
    {
        using var data=new LocalData(new LocalTarget());
        var q=As(data);
        var cmd=new TaskCommand("b_pack","periodic",null,91);
        var id=q.Dispatch(cmd,Guid.NewGuid(),false);
        Assert.Equal(id,q.Dispatch(cmd,Guid.NewGuid(),false));
        q.Dispatch(new("b_pack","cancel",id),Guid.NewGuid(),false);
        Assert.Throws<ArgumentException>(()=>q.Dispatch(new("master","backfill",Range:new("Product","10","2")),Guid.NewGuid(),false));
        Assert.Throws<ArgumentException>(()=>q.Dispatch(new("master","backfill",Range:new("Winner","1","2")),Guid.NewGuid(),false));
        Assert.Throws<UnauthorizedAccessException>(()=>As(data,3).Dispatch(new("master","backfill"),Guid.NewGuid(),false));
    }

    [LabFact]
    public async Task SourceContractFailsClosed()
    {
        var target=new LocalTarget();
        var p=target.Source("b_master");
        var obj=p.Objects.Single(o=>o.Name=="Product");
        await using var snap=await NandaSnapshot.Open(target.Reader(p),p,default,target.Roster);
        obj.Columns!["absent_field"]=["int(11)","YES",""];
        await Assert.ThrowsAsync<InvalidDataException>(()=>snap.Inspect(obj,default));
        obj.Columns.Remove("absent_field");
        obj.Columns["name"][2]="utf8mb4_bin";
        await Assert.ThrowsAsync<InvalidDataException>(()=>snap.Inspect(obj,default));
        var grant=target.Source("b_redeem");
        Assert.Throws<InvalidDataException>(()=>new LocalRoster().Allowed(grant with {Company=7307},grant.Objects[0]));
        Assert.Throws<InvalidOperationException>(()=>target.Reader(p with {Database=target.Source("master").Database}));
    }

    [LabFact]
    public void MissingWinnerKeepsAuthorizedEvidence()
    {
        using var data=new LocalData(new LocalTarget());
        var q=As(data);
        var row=q.Browse(new("b_redeem","t_activity_exchange_record")).Items.Single(x=>x.Id=="2");
        Assert.Contains("8181",row.Fields);
        Assert.Contains(q.Chain(new("b_redeem","t_activity_exchange_record","2")).Items,
            n=>n.Confidence=="关联缺失" && n.Basis.Contains("Winner"));
    }

    [LabFact]
    public void CatalogPinsTheSelectedFamilyAndRejectsMissingEditions()
    {
        using var data=new LocalData(new LocalTarget());
        var q=As(data);
        var catalog=q.Catalog().Where(x=>x.Company=="8308").ToArray();
        Assert.Equal(6,catalog.Length);
        var versions=catalog.ToDictionary(x=>x.Source,x=>x.Round);
        var request=new PathInput("b_master","Product","1",versions,Size:10);
        var first=q.Chain(request);
        Assert.Equal(versions,first.Versions);
        Assert.NotEmpty(q.Chain(request with{Page=2}).Items);
        Assert.Throws<InvalidOperationException>(()=>q.Chain(request with{Page=2,Versions=null}));
        versions.Remove("b_flow");
        Assert.Throws<InvalidOperationException>(()=>q.Chain(request));
    }

    [LabFact]
    public void ManagedAgentCannotIssueOrChangePermit()
    {
        var target=new LocalTarget();
        using var agent=new Sql(target.Open(target.Settings.Ods,"g1_pack_agent"));
        foreach(var sql in new[]{"SELECT COUNT(*) FROM int_nd_permit",
            "UPDATE int_nd_floor SET revision=revision WHERE 1=0",
            "INSERT INTO int_nd_permit SELECT * FROM int_nd_permit WHERE 1=0"})
            Assert.Equal(1142,Assert.Throws<MySqlConnector.MySqlException>(()=>agent.Write(sql)).Number);
    }

    [LabFact]
    public void LiveCheckpointsBindToExactClaimAndAuthorization()
    {
        var target=new LocalTarget();
        using var db=new Sql(target.Open(target.Settings.Ods,"g1_migrate"));
        using var data=new LocalData(target);
        using var main=data.Main();
        foreach(var p in data.Settings.Sources.Where(p=>p.Company is 7307 or 8308 && data.Managed(p.Alias)))
        {
            var rev=SourcePolicy.Revision(main,p,data.Settings.Org);
            Assert.Equal((long)p.Objects.Length,db.Number("""
                SELECT COUNT(*) FROM int_source_object s JOIN int_checkpoint c ON c.source_object_id=s.id
                JOIN int_run r ON r.id=c.scope_version_id AND r.state='Published'
                JOIN int_nd_permit a ON a.round_id=r.round_id AND a.attempt_no=r.attempt_no AND a.claim_token=r.fencing_token
                JOIN int_nd_floor f ON f.instance_name=a.instance_name AND f.revision=a.revision
                WHERE a.org_id=@p0 AND a.company_id=@p1 AND s.source_instance_id=@p2 AND f.instance_name=@p2
                 AND f.alias_name=@p3 AND a.revision=@p4 AND a.profile_ref=r.profile->>'$.ref' AND a.task_key=r.schedule_key
                """,data.Settings.Org,p.Company,p.Instance,p.Alias,rev));
        }
    }

    [LabFact]
    public void OldPublicationCannotWriteCurrentProjection()
    {
        using var data=new LocalData(new LocalTarget());
        using var db=data.Ods();
        var id=db.Number("SELECT MIN(round_id) FROM int_run WHERE source_object_id=401 AND state='Published'");
        var q=As(data);
        var input=new RebuildInput("master","Product",id.ToString());
        var result=q.Preview(input);
        Assert.Throws<InvalidOperationException>(()=>q.Rebuild(input with{Mapping=result.Mapping,Preview=result.Digest},Guid.NewGuid()));
    }
}
