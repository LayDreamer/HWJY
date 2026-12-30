#nullable enable
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using HWJY.Collector.Local;
using HWJY.Collector.Nanda;
using HWJY.Data;
using HWJY.Data.Contracts;
using MySqlConnector;
using Xunit;
using Xunit.Abstractions;

namespace ZhonTai.Admin.Tests.G1;

[Collection("G1 isolated lab"), Trait("G103","MySql")]
public sealed class SandboxTests(ITestOutputHelper output)
{
    private static Actor Operator(LocalData data)=>new(726122800002001L,0,data.Settings.Org);

    [LabFact]
    public async Task ScopeCountSchemaEvidenceAndPageIntegrity()
    {
        var target=new LocalTarget();
        Assert.True(target.Extended);
        using var data=new LocalData(target);
        var query=new Queries(data,Operator(data));
        var count=0;
        foreach(var source in LocalTarget.Sandbox())
        {
            var board=query.Board(new(source.Alias));
            Assert.Equal(board.Objects.Sum(x=>x.Rows),board.Governed);
            var publication=new PublishedReader(data).Current(source.Alias)!;
            await using var snap=await NandaSnapshot.Open(target.Open(source.Database,$"g1_{source.Alias}_read"),source,default,target.Roster);
            foreach(var obj in source.Objects)
            {
                var inspected=await snap.Inspect(obj,default);
                var current=board.Objects.Single(x=>x.Table==obj.Name);
                Assert.Equal(inspected.Schema,current.Schema);
                Assert.Equal(inspected.Count,current.Rows);
                Assert.Equal(current.Rows,current.Staged);
                Assert.True(current.Rows>0);
                var rows=publication.Rows(obj.Name);
                Assert.Equal(rows.Count,current.Rows);
                Assert.All(rows,x=>{
                    Assert.DoesNotContain(x.SourceId,new[]{"9000","3100009000"});
                    if(obj.Scope!="task") Assert.Equal("7307",x.Field(obj.Scope));
                    Assert.Equal(obj.Fields,x.Fields);
                });
                List<string> seen=[];
                for(var i=1;seen.Count<rows.Count;i++)
                {
                    var filter=new ScopeFilter(source.Alias,obj.Name,current.Round,Page:i,Size:33);
                    var page=query.Browse(filter);
                    Assert.Equal(rows.Count,page.Total);
                    Assert.NotEmpty(page.Items);
                    var exported=query.Browse(filter,true);
                    Assert.Equal(page.Items,exported.Items);
                    foreach(var row in page.Items)
                    {
                        Assert.DoesNotContain("LAB-A",row.Fields);
                        Assert.DoesNotContain("LAB-M",row.Fields);
                        seen.Add(row.Id);
                    }
                }
                Assert.Equal(rows.Select(x=>x.SourceId),seen);
                output.WriteLine($"ND{obj.Id-400:00} {obj.Name} source={inspected.Count} staged={current.Staged} published={current.Rows} queried={seen.Count} round={current.Round}");
                count++;
            }
        }
        Assert.Equal(40,count);
    }

    [LabFact]
    public void CrossScopeGrantAndDmlBoundaries()
    {
        var target=new LocalTarget();
        using var data=new LocalData(target);
        var query=new Queries(data,Operator(data));
        Assert.Throws<UnauthorizedAccessException>(()=>query.Browse(new("flow","Winner")));
        Assert.Throws<UnauthorizedAccessException>(()=>query.Browse(new("master","Sheet2")));
        Assert.Throws<UnauthorizedAccessException>(()=>query.Board(new("unknown")));
        Assert.Throws<UnauthorizedAccessException>(()=>new Queries(data,new(726122800002004L,0,data.Settings.Org)).Board(new("master")));
        Assert.Throws<UnauthorizedAccessException>(()=>new Queries(data,new(726122800002003L,0,data.Settings.Org)).Browse(new("master","Product"),true));
        using var agent=new Sql(target.Open(target.Settings.Ods,"g1_pack_agent"));
        foreach(var sql in new[]{"UPDATE int_run SET state='Failed' WHERE 1=0","CREATE TABLE nd_permission_probe(id INT)",
            "CALL sp_nd_schedule('G103-flow','forbidden',0)","SELECT COUNT(*) FROM int_run"})
            Assert.Contains(Assert.Throws<MySqlException>(()=>agent.Write(sql)).Number,new[]{1142,1370,1044});
        Assert.Throws<MySqlException>(()=>target.Open(target.Settings.Main,"g1_pack_agent"));
        using var read=new Sql(target.Open("hwjy_nd_sandbox","g1_pack_read"));
        Assert.Throws<MySqlException>(()=>read.Number("SELECT COUNT(*) FROM Winner"));
        Assert.Throws<MySqlException>(()=>read.Write("UPDATE PTask SET status=status WHERE 1=0"));
        var wrong=agent.Number("SELECT 1");
        Assert.Equal(1,wrong);
    }

    [LabFact]
    public void NoInferenceOrDoubleCounting()
    {
        var target=new LocalTarget();
        using var data=new LocalData(target);
        var query=new Queries(data,Operator(data));
        EvidencePage Read(string source,string name)=>query.Browse(new(source,name));
        Assert.Contains("001.",Read("master","Product").Items[0].Fields);
        Assert.True(Read("flow","SheetDetail").Total>100);
        Assert.Contains("数量相同但单位不可比",Read("flow","SheetItem").Items[0].Note);
        Assert.Contains(Read("flow","Stock").Items,x=>x.Note.Contains("负库存"));
        Assert.Contains(Read("pack","CodeRelation").Items,x=>x.Note.Contains("循环"));
        Assert.Contains(Read("campaign","Sails").Items,x=>x.Note.Contains("禁止推定"));
        Assert.Contains(Read("redeem","t_activity_order_item").Items,x=>x.Note.Contains("引用缺失"));
        Assert.All(Read("events","Winner").Items,x=>Assert.Contains("未",x.Note));
        Assert.Equal(2,Read("events","wx_mch_pay_log").Items.Count(x=>x.Note.Contains("不累加")));
        Assert.Equal(4,Read("events","SailsScanLog").Total);
        var first=query.Browse(new("flow","SheetDetail",Size:100));
        var next=query.Browse(new("flow","SheetDetail",first.Round,Page:2,Size:100));
        Assert.Equal(first.Summary,next.Summary);
        Assert.Empty(first.Items.Select(x=>x.Id).Intersect(next.Items.Select(x=>x.Id)));
    }

    [LabFact]
    public async Task OldProfileIsIndependentAndSchemaDriftFails()
    {
        var target=new LocalTarget();
        using var data=new LocalData(target);
        using var ods=data.Ods();
        var first=ods.Number("SELECT MIN(round_id) FROM int_run WHERE source_object_id=401 AND state='Published'");
        var old=new PublishedReader(data).Restore("master",first);
        Assert.Equal(6,old.Rows("Product").Count);
        Assert.Throws<System.IO.InvalidDataException>(()=>new PublishedReader(data).Restore("master",first,"{}"));
        var p=target.Source("master");
        var obj=p.Objects[0];
        obj.Columns!["id"][0]="int(10) unsigned";
        await using var snap=await NandaSnapshot.Open(target.Open(p.Database,"g1_master_read"),p,default,target.Roster);
        await Assert.ThrowsAsync<System.IO.InvalidDataException>(()=>snap.Inspect(obj,default));
        output.WriteLine($"first={first}, current={new PublishedReader(data).Current("master")!.Round}, old contract restored, wrong input and wrong type rejected");
    }

    [LabFact]
    public void IndexedTraceOverOneHundredAndDistinctCounting()
    {
        var target=new LocalTarget();
        using var data=new LocalData(target);
        var q=new Queries(data,Operator(data));
        var current=new PublishedReader(data).Current("activity")!;
        var template=Relationships.Build(current,target.Source("activity").Company.ToString()).Lines.Single();
        // This transaction only inserts synthetic DTOs into a reserved, non-published round. Never change either source.
        using var main=target.Open(data.Settings.Main,"g1_migrate");
        using var tx=main.BeginTransaction();
        using var db=new Sql(main,tx);
        const long round=-103;
        var lines=new List<Link>();
        var rows=new List<Observation>();
        for(var i=1;i<=151;i++)
        {
            var line=template.Line with {Line=i.ToString(),Round=round.ToString(),ProductName="LAB",CompanyName="LAB"};
            lines.Add(template with {Line=line});
            rows.Add(new(i,206,round,round,i.ToString(),"{\"v\":{\"id\":"+i+"}}","2026-12-01 00:00:00",null));
        }
        lines.Add(template with {Line=lines[0].Line with {Link="998",Activity="998"}});
        var pub=new Publication(round,1,"activity",new(),new(){["SheetDetail"]=rows,["Product"]=[]});
        SampleIndex.Save(db,data.Settings.Org,pub,new(lines,[],Relationships.Summarize([])));
        var a=q.IndexedTrace(db,round,1,new(Size:100));
        var b=q.IndexedTrace(db,round,1,new(Page:2,Size:100));
        Assert.Equal(152,a.Total);
        Assert.Equal(100,a.Items.Count);
        Assert.Equal(52,b.Items.Count);
        Assert.Equal(152,a.Items.Concat(b.Items).Select(x=>(x.Line,x.Link)).Distinct().Count());
        Assert.Equal(151,a.Summary.Lines);
        Assert.Equal(604,a.Summary.Quantity);
        Assert.Equal(4,a.Summary.Units);
        Assert.Equal(2,a.Summary.Scans);
        Assert.Equal(a.Summary,b.Summary);
        tx.Rollback();
        output.WriteLine("152 associations, pages 100/52, 151 unique details, quantity 604, 4 units, 2 events, rolled back");
    }

    [LabFact]
    public void SchedulingIsIdempotentAndScopeBound()
    {
        var target=new LocalTarget();
        using var data=new LocalData(target);
        var q=new Queries(data,Operator(data));
        var request=Guid.NewGuid();
        var cmd=new TaskCommand("pack","periodic",null,120);
        var id=q.Dispatch(cmd,request,false);
        Assert.Equal(id,q.Dispatch(cmd,request,false));
        Assert.Throws<InvalidOperationException>(()=>q.Dispatch(cmd with {Seconds=45},request,false));
        foreach(var action in new[]{"pause","resume","cancel"})
            Assert.Equal(id,q.Dispatch(new("pack",action,id),Guid.NewGuid(),false));
        Assert.Throws<InvalidOperationException>(()=>q.Dispatch(new("pack","resume",id),Guid.NewGuid(),false));
        Assert.Throws<UnauthorizedAccessException>(()=>q.Dispatch(new("flow","replay",id),Guid.NewGuid(),true));
    }
}
