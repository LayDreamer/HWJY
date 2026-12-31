using System.Text.Json;
using HWJY.Collector.Core;
using HWJY.Collector.Offline;
using HWJY.Collector.Offline.Tests;
using HWJY.Collector.Ets;
using HWJY.Collector.Nc;
using HWJY.Collector.Eas;
using HWJY.Collector.Oa;

int passed=0;
string suite="";
void Expect(bool condition,string test)
{
    if(!condition) throw new Exception("FAIL "+suite+" "+test);
    Console.WriteLine($"PASS {suite} {test}");
    passed++;
}
async Task Reject<T>(Func<Task> work,string test) where T:Exception
{
    try {await work();}
    catch(T) {Expect(true,test);return;}
    Expect(false,test);
}
static Row Set(Row r,string field,string value) => r with {Data=new(r.Data){[field]=value}};
static Image Replace(Image i,Row old,Row next) => i with {Rows=i.Rows.Select(r=>r.Locator==old.Locator?next:r).ToArray()};
static Image Add(Image i,Row next) => i with {Rows=[..i.Rows,next],Count=i.Count+1};
static async Task<List<Page>> Read(FixtureSnapshot snapshot,ObjectProfile table,Cursor? cursor=null,CancellationToken ct=default)
{
    List<Page> pages=[];
    await foreach(var p in snapshot.Pages(table,cursor,ct)) pages.Add(p);
    return pages;
}
var full=FixtureSnapshot.Full;
Adapter[] adapters=[new EtsAdapter(),new NcAdapter(),new EasAdapter(),new OaAdapter()];
foreach(var a in adapters)
{
    suite=a.Source;
    var plan=Wire.Load<Plan>(suite,"synthetic");
    var image=Wire.Load<Image>(suite,"sample");
    var first=image.Rows[0];
    var dependency=a.Shapes.First(s=>s.Depends.Length>0);
    await Reject<InvalidDataException>(()=>FixtureSnapshot.Open(a,plan with {Objects=[dependency.Name]},
        new MockApi(image),full,default),"dependency closure");
    Task<FixtureSnapshot> Open(Image i) => FixtureSnapshot.Open(a,plan,new MockApi(i),full,default);
    async Task Bad(Image i,string code)
    {
        await using var invalid=await Open(i);
        Expect(invalid.Review.Issues.Any(x=>x.Code==code && x.Blocks),code);
        await Reject<InvalidDataException>(()=>invalid.Verify(default),"blocked "+code);
    }
    var api=new MockApi(image);
    foreach(var (name,invalid) in new (string,Plan)[]{
        ("missing",null!),("disabled",Wire.Load<Plan>(suite,"disabled")),("formal",plan with {Formal=true}),
        ("approval",plan with {Approval=""}),("company",plan with {Scope=plan.Scope with {Company=1}}),
        ("source",plan with {Scope=plan.Scope with {Source="Other"}}),("org",plan with {Scope=plan.Scope with {Org="Other"}}),
        ("instance",plan with {Scope=plan.Scope with {Instance="Other"}}),
        ("book",plan with {Scope=plan.Scope with {Book="Other"}}),("object",plan with {Objects=["*"]}),
        ("page",plan with {Page=0}),("period",plan with {FirstPeriod="2026-14"})})
        await Reject<InvalidDataException>(()=>FixtureSnapshot.Open(a,invalid,api,full,default),"deny "+name);
    Expect(api.Calls==0,"reject before read");
    await Reject<InvalidDataException>(()=>Open(image with {Count=0}),"truncation");
    await Reject<InvalidDataException>(()=>Open(image with {Identity=image.Identity with {Instance="Other"}}),"wrong peer");
    await Reject<InvalidDataException>(()=>Open(Replace(image,first,first with {Scope=first.Scope with {Company=902}})),"foreign row");
    await Bad(Replace(image,first,Set(first,"Extra","DO_NOT_LOG")),"Shape");
    await Bad(Add(image,first with {Original="conflict"}),"VersionConflict");
    await using var repeat=await Open(Add(image,first with {Batch="hwjy_src01_replay"}));
    Expect(!repeat.Review.Blocked && repeat.Selected==image.Count && repeat.Review.Issues.Any(x=>x.Code=="Replay"),"duplicate");
    await Bad(Add(image,first with {Version=90,Changed=first.Changed.AddDays(-1)}),"VersionTime");
    await using var snap=await FixtureSnapshot.Open(a,plan,new SyntheticFile(a),full,default);
    await snap.Verify(default);
    Expect(snap.Selected==image.Count && snap.Observed==image.Count,"file totals");
    var read=new List<Row>();
    foreach(var obj in snap.Profile.Objects)
    {
        var (schema,count)=await snap.Inspect(obj,default);
        var pages=await Read(snap,obj);
        Expect(schema==a.Shapes.Single(s=>s.Name==obj.Name).Schema && schema.Length==64 &&
            pages.Count==(count+plan.Page-1)/plan.Page && pages.All(p=>p.Batch.Rows.Length<=plan.Page) &&
            pages.Select(p=>p.Batch.Digest).SequenceEqual((await Read(snap,obj)).Select(p=>p.Batch.Digest)),"schema/pages "+obj.Name);
        read.AddRange(pages.SelectMany(p=>p.Batch.Rows).Select(Wire.Parse<Row>));
    }
    Expect(read.Select(x=>x.Locator).ToHashSet().SetEquals(image.Rows.Select(x=>x.Locator)) &&
        read.All(x=>x.Batch==first.Batch) && read.Count==image.Count,"lineage");
    var big=snap.Profile.Objects.First(o=>read.Count(r=>r.Object==o.Name)>plan.Page);
    await Reject<InvalidDataException>(()=>Read(snap,big with {Fields=["Other"]}),"altered fields");
    var complete=await Read(snap,big);
    var checkpoint=complete[0].Next;
    await using var reopen=await Open(image);
    var tail=await Read(reopen,reopen.Profile.Objects.Single(o=>o.Name==big.Name),checkpoint);
    Expect(complete.Skip(1).Select(x=>x.Batch.Digest).SequenceEqual(tail.Select(x=>x.Batch.Digest)),"resume");
    await Reject<InvalidDataException>(()=>Read(snap,big,checkpoint with {PrefixDigest="bad"}),"cursor digest");
    await using var changed=await Open(image with {Snapshot="other"});
    await Reject<InvalidDataException>(()=>Read(changed,changed.Profile.Objects.Single(o=>o.Name==big.Name),checkpoint),"stale checkpoint");
    await Reject<InvalidDataException>(()=>snap.Reopen(a,plan,new MockApi(Replace(image,first,
        first with {Batch="changed"})),full,default),"content drift");
    await Reject<JsonException>(()=>Task.FromResult(Wire.Parse<Plan>(
        JsonSerializer.Serialize(plan).Insert(1,"\"extra\":1,"))),"unapproved config field");
    await Reject<JsonException>(()=>Task.FromResult(Wire.Parse<Plan>(
        JsonSerializer.Serialize(plan).Insert(1,"\"Page\":1,"))),"duplicate config field");
    var cut=read.Min(x=>x.Changed);
    await using var delta=await FixtureSnapshot.Open(a,plan,api,new(cut,full.Through,TimeSpan.Zero),default);
    Expect(delta.Selected>0 && delta.Selected==read.Count(x=>x.Changed>cut),"incremental");
    await using var overlap=await FixtureSnapshot.Open(a,plan,api,new(cut,cut.AddTicks(1),TimeSpan.FromTicks(1)),default);
    Expect(overlap.Selected==read.Count(x=>x.Changed==cut),"tie and overlap");
    await using var retry=await FixtureSnapshot.Open(a,plan,new MockApi(image,1),full,default);
    Expect(retry.Attempts==2,"api retry");
    await Reject<TimeoutException>(()=>FixtureSnapshot.Open(a,plan with {TimeoutMs=15},new MockApi(image,hang:true),full,default),"timeout");
    using var stop=new CancellationTokenSource(20);
    await Reject<OperationCanceledException>(()=>FixtureSnapshot.Open(a,plan,new MockApi(image,hang:true),full,stop.Token),"cancel fetch");
    await Reject<OperationCanceledException>(()=>Read(snap,big,null,stop.Token),"cancel read");
    foreach(bool ack in new[]{false,true})
    {
        var store=new MemoryStore(snap.Profile,a.Shapes.ToDictionary(x=>x.Name,x=>x.Schema),ack);
        var runner=new CollectionRunner(snap.Profile,store,ct=>snap.Reopen(a,plan,api,full,ct),
            ex=>ex is TimeoutException);
        await runner.Run("hwjy_src01",default);
        await runner.Run("hwjy_src01",default);
        Expect(store.Claims==3 && store.Failures==1 && store.Publications==1 && store.Total==image.Count,
            ack?"lost publish ack":"stage failure recovery");
    }
    Row One(string obj)=>image.Rows.First(r=>r.Object==obj);
    switch(suite)
    {
        case "Ets":
            var cols=new Dictionary<string,string>{{"CorpCode","901"},{"Code","0x "},{"ResCode","R"}};
            Expect(EtsKeys.Locate("APS.APS_CodeData",cols,"901").Contains("[\"901\",\"0x \",\"R\"]") &&
                EtsKeys.Locate("RES.Res_CodeData",cols,"901").Contains("[\"901\",\"R\",\"0x \"]"),"ordered physical keys");
            var code=read.Single(x=>x.Object=="Code" && x.Get("Level")=="Bottle");
            Expect(code.Get("Code")=="0000000000000000aZ  " && EtsAdapter.Search(code.Get("Code")).EndsWith("AZ"),"raw and query");
            Expect(EtsAdapter.Conflicts(read,["00Ab "]).Length==1 && EtsAdapter.Conflicts(read,["00AB"]).Length==0,"Nanda same value");
            Expect(read.Count(x=>x.Object=="Code" && x.Get("Item")=="U2")==4,"same item");
            Expect(read.Count(x=>x.Object=="Packing" && x.Active(new(2026,2,1)))==3 && read.Count(x=>x.Object=="Pair")==2,"packing history");
            Expect(snap.Review.Issues.Any(x=>x.Code=="ETS.SearchCollision"),"fold collision");
            var expired=read.Single(x=>x.Id=="PK2");
            await Bad(Replace(image,expired,expired with {Until=null}),"ETS.Level");
            var pack=One("Packing");
            await Bad(Replace(image,pack,Set(pack,"Child",code.Id)),"ETS.Level");
            var swap=One("Replacement");
            var old=image.Rows.Single(x=>x.Id==swap.Get("Old"));
            await Bad(Replace(image,old,old with {Until=null}),"ETS.OldStillActive");
            await Bad(Replace(image,old,Set(old,"Partition","RES_DAT_2025.Res_CodeData")),"ETS.Shard");
            await Bad(Replace(image,old,Set(old,"Code","00AB")),"ETS.PhysicalKey");
            var scan=One("Scan");
            await Bad(Replace(image,scan,Set(scan with {BusinessDate=swap.From},"CodeRef",old.Id)),"ETS.MissingOrInactive");
            Expect(One("Prize").Status=="Won" && scan.Status=="Observed" &&
                read.Any(r=>r.Object=="Redemption" && r.Status=="Cancelled"),"separate historical evidence");
            break;
        case "Nc": case "Eas":
            var entry=One("Entry");
            var voucher=One("Voucher");
            Expect(entry.Get("Amount")=="12.34000000" && Finance.Posted(voucher) &&
                !Finance.Posted(voucher with {Status="Draft"}),"scale and status");
            await Bad(Replace(image,entry,Set(entry,"LocalAmount","0.00000001")),"Voucher.Unbalanced");
            await Bad(Replace(image,entry,Set(entry,"Voucher","other")),"Entry.Orphan");
            await Bad(Replace(image,entry,Set(entry,"Quantity","0.123456789")),"Entry.PrecisionOrSide");
            await Bad(Add(image,voucher with {Id="other"}),"Voucher.Duplicate");
            await Bad(Replace(image,voucher,Set(voucher,"Period","2025-01")),"Voucher.Period");
            if(suite=="Nc")
            {
                var red=read.Single(x=>x.Status=="Red");
                Expect(snap.Review.Issues.Count(x=>x.Code=="Voucher.CrossPeriod")==2 &&
                    red.Original==voucher.Id && read.Any(x=>x.Status=="Corrected"),"red and correction");
                await Bad(Replace(image,red,red with {Original=""}),"Voucher.MissingOriginal");
            }
            else
            {
                var doc=One("Document");
                Expect(EasAdapter.ConfirmedSale(doc) && !EasAdapter.ConfirmedSale(doc with {Status="Cancelled"}),"sale state");
                Expect(snap.Review.Issues.Any(x=>x.Code=="Document.CrossPeriod"),"return");
                await Bad(Replace(image,doc,doc with {Status="Cancelled"}),"Document.OriginalState");
                await Bad(Replace(image,voucher,Set(voucher,"Document","other")),"Voucher.Document");
                var stock=read.Single(x=>x.Object=="Document" && x.Get("Kind")=="StockOut");
                var detail=read.Single(x=>x.Object=="Detail" && x.Get("Document")==stock.Id);
                await Bad(Replace(image,detail,Set(detail,"StockEvidence","-")),"Detail.StockEvidence");
                await Bad(Replace(image,detail,Set(detail,"Document","other")),"Detail.Orphan");
            }
            break;
        case "Oa":
            var root=One("Department");
            await Bad(Replace(image,root,Set(root,"Parent","B")),"OA.Cycle");
            var manager=One("Employee");
            await Bad(Replace(image,manager,Set(manager,"StaffNo","SP2")),"OA.StaffNo");
            await Bad(Replace(image,manager,Set(manager,"Subject","TESTP2")),"OA.Identity");
            await Bad(Replace(image,manager,Set(manager,"Manager","P2")),"OA.Cycle");
            var jobs=OaAdapter.Candidates(image.Rows,new(2026,1,1));
            Expect(jobs.Length==2 && jobs.Any(x=>x.Role=="PartTime"),"part time");
            Expect(OaAdapter.Candidates(image.Rows,new(2026,2,1)).Single().Department=="B","transfer");
            Expect(OaAdapter.Candidates(image.Rows,new(2026,3,1)).Length==0,"left");
            var job=read.Single(x=>x.Id=="Y");
            await Bad(Replace(image,job,job with {Until=null}),"OA.Assignment");
            Expect(read.Any(x=>x.Object=="Flow" && x.Status=="Withdrawn" && x.Get("Document")=="REF"),"workflow");
            break;
    }
}

suite="D05";
var nc=Wire.Load<Image>("Nc","sample");
var eas=Wire.Load<Image>("Eas","sample");
var n=Evidence.From(nc.Rows[0],nc.Rows[1]);
var e=Evidence.From(eas.Rows[0],eas.Rows[1],eas.Rows.Single(x=>x.Object=="Voucher"));
var ret=Evidence.From(eas.Rows[2],eas.Rows[3]);
void Pair(string label,Evidence[] rows,params string[] expected)
{
    var result=Reconciliation.Compare(rows,new(n.Scope,rows.FirstOrDefault(x=>x.Scope.Source=="Eas")?.Scope??e.Scope,"2026-01","2026-12"));
    var codes=result.SelectMany(x=>x.Reasons).Distinct().ToArray();
    Expect(expected.All(codes.Contains) && codes.Contains("权威来源待确认") &&
        (expected.Contains("确认一致")==codes.Contains("确认一致")),label);
    Console.WriteLine($"FINDING {label} {string.Join('|',codes)}");
}
var same=e with {Scope=e.Scope with {Org=n.Scope.Org}};
Pair("old",[n],"仅NC");
Pair("new",[e with {Period="2026-12"}],"仅EAS");
Pair("org",[n,e],"组织映射待核","候选重复");
Pair("match",[n,same],"确认一致","候选重复");
Pair("duplicate",[n,n with {Version=2},same],"候选重复","多版本或多行");
Expect(Reconciliation.Compare([n,n with {Version=2},e],new(n.Scope,e.Scope,"2026-01","2026-12"))
    .All(f=>f.Nc!=null && f.Eas!=null && !f.Reasons.Contains("仅NC")),"multiple candidates retained");
Pair("reversal",[n,same with {State="Reversed",Original=n.Document}],"冲销待核");
Pair("adjustment",[n with {State="Corrected",Version=2},same],"状态或更正待核","版本待核");
Pair("return",[n,ret],"冲销待核","期间差异");
Pair("amount",[n,same with {Home="89.12345677"}],"金额差异");
Pair("quantity",[n,same with {Quantity="1.00000002"}],"数量差异");
Pair("missing",[n,ret with {Original="missing"}],"原单缺失");
await Reject<InvalidDataException>(()=>Task.FromResult(Reconciliation.Compare([n,e],
    new(n.Scope,e.Scope with {Company=902},"2026-01","2026-12"))),"scope");
Console.WriteLine($"TOTAL PASS {passed}");
