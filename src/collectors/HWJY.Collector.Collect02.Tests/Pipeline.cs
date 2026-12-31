using System.Diagnostics;
using System.Text.Json;
using HWJY.Collector.Core;
using HWJY.Collector.Segmented;
using HWJY.Collector.Ets;
using HWJY.Collector.Nc;
using HWJY.Collector.Eas;
using HWJY.Collector.Oa;
using HWJY.Data;
using HWJY.Data.Contracts;
using HWJY.Data.Contracts.Data01;
using HWJY.Data.Data01;
using MySqlConnector;
using Nanda.Segments;
using Scope=HWJY.Data.Contracts.Data01.Scope;
using Offline=HWJY.Collector.Offline;

internal static partial class Lab
{
    static Scope Principal(string org="71")=>new("T1",org,"reader",["read","run","adopt","audit"]);
    static void Access(MySqlConnection main,FeedKey key,string org)
    {
        Exec(main,$"INSERT INTO mdm_d01_scope(tenant,org) VALUES('T1','{org}')");
        foreach(var capability in new[]{"read","run","adopt","audit"})
            Exec(main,$"INSERT INTO int_c02_access VALUES('T1','{org}',{key.Company},'{key.Source}','{key.Instance}','{key.Consumer}','reader','{capability}')");
    }
    static void Denied(Action action,string result)
    {
        try { action(); }
        catch(Reject ex) when(ex.Message==result) {Pass("denied "+result);return;}
        catch(MySqlException ex) when(ex.Number is 1142 or 1143 or 1044 or 1370 && result=="SQL") {Pass("denied SQL "+ex.Number);return;}
        throw new InvalidDataException("Allowed."+result);
    }
    static async Task<int> Main(string[] args)
    {
        if(args is ["segment-agent"]) return await Agent();
        if(args is not ["pipeline"] || !Env("SRC_HOST").StartsWith("hwjy-c02-") || !Env("ODS_HOST").StartsWith("hwjy-c02-")) return 2;
        try
        {
            Install();
            using var src=Open(true,true);
            using var ods=new MySqlConnection(new MySqlConnectionStringBuilder {
                Server="127.0.0.1",Port=uint.Parse(Env("ODS")),UserID="root",Password=Env("ODS_ROOT"),
                Database=OdsDb,AllowUserVariables=true,Pooling=false,SslMode=MySqlSslMode.Required}.ConnectionString);
            ods.Open();
            Check(S(ods,"SELECT @@hostname")==Env("ODS_HOST"),"ods identity");
            using var main=Open(false,true,true);
            var p=Profile(src,true);
            p.Scope["Product"]=new(1,25000);
            Setup(ods,main,p);
            Exec(main,FileSql("20261231.902.up"));
            Periods(main);
            Exec(main,FileSql("20261231.902.down"));
            Exec(main,FileSql("20261231.902.up"));
            Pass("Data02 period up/down/up");
            var runtime=new Runtime(p);
            using var data=new LocalData(runtime);
            using(var stage=Stage())
            {
                Denied(()=>Exec(stage,"INSERT INTO int_nd_permit(round_id) VALUES(0)"),"SQL");
                Denied(()=>Exec(stage,"UPDATE ods_control SET permit=1"),"SQL");
                Denied(()=>Exec(stage,"SELECT * FROM collect02_main.int_nd_task"),"SQL");
            }
            using(var read=runtime.Open(OdsDb,"g1_ods_query")) Denied(()=>Exec(read,"SELECT * FROM ods_item"),"SQL");
            using(var read=Open(true)) Denied(()=>Exec(read,"UPDATE Product SET id=id WHERE 1=0"),"SQL");
            foreach(var adapter in new Offline.Adapter[]{new EtsAdapter(),new NcAdapter(),new EasAdapter(),new OaAdapter()})
            {
                var pub=new Offline.OfflinePublication(()=>runtime.Open(OdsDb,"offline_stage"));
                var a=adapter.Fixture;
                string name=a.Source.ToUpperInvariant();
                Exec(main,$"""
                    INSERT INTO int_nd_policy VALUES('{name}',71,'{a.Instance}',{a.Company},1,1,1);
                    INSERT INTO int_nd_task(org_id,alias_name,kind,state,period_sec,due_at,actor)
                    VALUES(71,'{name}','offline','Queued',0,UTC_TIMESTAMP(6),5);
                    """);
                var work=new SegmentDispatch(data);
                int n=0;
                var fileId=(await work.FileNext(name,a.Instance,a.Company,a.Org,
                    async (id,ct)=>n=await pub.Publish(adapter,id,ct),default))!.Value;
                Check(n==await pub.Publish(adapter,fileId,default),"offline replay");
                var file=new FeedKey(name,a.Instance,a.Company,fileId.ToString(),"review");
                Access(main,file,a.Org);
                var f=new BatchFeed(data,Principal(a.Org));
                var final=f.Step(file);
                Check(final.Complete && final.Governed==n,"offline");
                var page=f.Read(final.Version,0);
                Check(page.Items.All(x=>x.Status=="Pending" && x.Fact.Reason!="InvalidSourceRow"),"offline evidence");
                f.Confirm(page,Decide(page));
                Check(f.Results(final.Version,0).Length==n,"offline results");
                Check(f.Trace(final.Version,1).EvidenceHash.Length==64,"offline trace");
                Pass($"offline {a.Source} published={n} governed={n} pending={n} replayAdded=0");
            }
            Seed(src);
            Exec(src,"""
                UPDATE Product SET spec='B12' WHERE id=1;
                UPDATE Sheet SET type='DATA02_TEST',sorder='D02-1',status='finish',unit='箱',io_time='2026-01-01' WHERE id=1;
                """);
            var feed=new BatchFeed(data,Principal());
            var k=new FeedKey("Nanda",p.Instance,1,"1","catalog");
            Access(main,k,"71");
            var g=new Governance(data);
            var maker=new Scope("T1","71","maker",["read","edit","approve"]);
            var reviewer=maker with {Actor="reviewer"};
            string Change(Scope actor,Change c)=>JsonSerializer.SerializeToElement(g.Change(actor,c,Guid.NewGuid())).GetProperty("ids")[0].GetString()!;
            string RuleId(Rule rule)=>Change(maker,new("Submit","","evidence",[rule]));
            var item=new Rule("Object","Product","SKU1","2020-01-01T00:00:00Z","2099-01-01T00:00:00Z","Nanda",p.Instance,Basis:"fixture",Name:"SKU1");
            var id=RuleId(item);
            Denied(()=>Change(maker,new("Approve",id,"approval")),"FourEyes");
            Change(reviewer,new("Approve",id,"approval"));
            string map="";
            var dispatch=new SegmentDispatch(data);
            var session=new SegmentSession(()=>Open(true),Stage);
            Exec(main,"INSERT INTO int_nd_task(org_id,alias_name,kind,state,period_sec,due_at,actor) VALUES(71,'Nanda','segment','Queued',0,UTC_TIMESTAMP(6),5)");
            using(var timeout=new CancellationTokenSource())
            {
                try
                {
                    await dispatch.Next("Nanda",p.Fingerprint,1,async (key,round,roster,permit,pulse,token)=>{
                        await session.Run(key,round,p,roster,permit,x=>{
                            timeout.CancelAfter(20);
                            if(!token.WaitHandle.WaitOne(2000)) throw new Exception("timer");
                        },token);
                    },timeout.Token);
                    throw new Exception("missed timeout");
                }
                catch(OperationCanceledException)
                {
                    Check(S(ods,"SELECT COUNT(*) FROM int_c02_release")=="0","timeout hidden");
                    Pass("center deadline cancellation after page invisible");
                }
            }
            var timer=Stopwatch.StartNew();
            int previous=1;
            foreach(int total in new[]{199,200,201,10001,20040,431059})
            {
                bool big=total==431059;
                int products=big?1:total-39;
                if(big){Exec(src,"DELETE FROM Product WHERE id>1");Expand(src);}
                else for(int i=previous;i<products;)
                {
                    int upper=Math.Min(products-i,i);
                    Exec(src,$"INSERT INTO Product(id,company_id,pcode,`delete`) SELECT id+{i},1,concat('S',id+{i}),0 FROM Product WHERE id<={upper}");
                    i+=upper;
                }
                previous=products;
                Exec(main,"INSERT INTO int_nd_task(org_id,alias_name,kind,state,period_sec,due_at,actor) VALUES(71,'Nanda','segment','Queued',0,UTC_TIMESTAMP(6),5)");
                int attempts=0,reused=0;
                Receipt? receipt=null;
                async Task Capture(string key,long round,ApprovedKeys roster,Action<Grant> permit,Action pulse,CancellationToken token)
                {
                    attempts++;
                    if(total==199 && attempts==1)
                    {
                        try { await dispatch.Next("Nanda",p.Fingerprint,1,Capture,token); throw new Exception("concurrent"); }
                        catch(InvalidOperationException ex) when(ex.Message=="G1.Busy"){ Pass("concurrent center excluded"); }
                    }
                    if(total==199 && attempts==1)
                    {
                        try
                        {
                            await session.Run(key,round,p,roster,claim=>{
                                permit(claim);
                                Exec(ods,"UPDATE int_nd_permit SET claim_token=claim_token+1 WHERE round_id="+round);
                            },_=>{},token);
                            throw new Exception("accepted stale token");
                        }
                        catch(MySqlException ex) when(ex.Number==1644 && ex.Message=="G1.Retired")
                        {
                            Check(S(ods,"SELECT COUNT(*) FROM int_c02_release")=="0","invisible token");
                            Pass("center permit stale claim token rolled back");
                            throw new IOException();
                        }
                    }
                    if(total==199)
                    {
                        receipt=await Independent(key,round,p,roster,permit,pulse,token);
                        var again=await session.Run(key,round,p,roster,_=>throw new Exception("permit twice"),_=>{},token);
                        Check(again.Reconciled && again.Digest==receipt.Digest,"agent replay");
                        return;
                    }
                    receipt=await session.Run(key,round,p,roster,permit,x=>{
                        reused=Math.Max(reused,x.Reused);
                        if(x.Page==1) pulse();
                        if(big && attempts==1 && x.Rows>10500)
                        {
                            Check(S(ods,$"SELECT COUNT(*) FROM ods_c02_rows WHERE run_id={round}")=="0","partial capture");
                            Pass("interrupt staged="+x.Rows+" visible=0");
                            throw new IOException();
                        }
                    },token);
                    var replay=await session.Run(key,round,p,roster,_=>throw new Exception("permit twice"),_=>{},token);
                    Check(replay.Reconciled && replay.Digest==receipt.Digest,"capture replay");
                }
                timer.Restart();
                long batch=(await dispatch.Next("Nanda",p.Fingerprint,1,Capture,default))!.Value;
                Check(receipt!.Rows==total && (!big||reused>20),"published");
                Console.WriteLine($"CAPTURE batch={batch} total={total} parts={receipt.Segments} pages={receipt.Pages} bytes={receipt.Bytes} retries={attempts-1} reused={reused} ms={timer.ElapsedMilliseconds} replayAdded=0");
                k=k with {Batch=batch.ToString()};
                timer.Restart();
                FeedProgress state=feed.Step(k);
                if(total==199)
                {
                    var before=state.Version;
                    var missing=feed.Read(before,0).Items.Single(x=>x.Object=="Product" && x.Fact.SourceKey=="1");
                    Check(missing.Fact.Reason=="MissingMapping" && missing.Status=="Pending","missing");
                    var raw=feed.Trace(before,missing.Sequence);
                    map=RuleId(item with {Kind="Mapping",Key="1",Code="S1"});
                    Denied(()=>Change(maker,new("Approve",map,"approval")),"FourEyes");
                    Change(reviewer,new("Approve",map,"approval"));
                    Products(main,data);
                    var unit=RuleId(item with {Kind="Unit",Spec="B12",Unit="箱",Code="瓶",Numerator=12});
                    Change(reviewer,new("Approve",unit,"approval"));
                    Denied(()=>feed.Read(before,0),"StaleOrMissing");
                    state=feed.Step(k);
                    IBatchFeed consumption=feed;
                    var page=consumption.Read(state.Version,0);
                    var approved=page.Items.Single(x=>x.Sequence==missing.Sequence);
                    Check(approved.Status=="Ready" && approved.Fact.Standard=="SKU1" &&
                        before.Digest==state.Version.Digest && before.Revision!=state.Version.Revision &&
                        consumption.Read(state.Version,0).Proof==page.Proof,"regovern");
                    Vouchers(src,main,data,p.Instance,state.Version);
                    var done=consumption.Confirm(page,Decide(page));
                    var trace=consumption.Trace(state.Version,approved.Sequence);
                    Check(done==total && trace.Decision=="Adopted" && trace.EvidenceHash==raw.EvidenceHash &&
                        trace.Mapping!=null && consumption.Status(k).Acknowledged==total,"trace");
                    state=consumption.Status(k);
                    Pass($"DATA02 instance={p.Instance} batch={batch} digest={before.Digest} before={before.Revision}:MissingMapping maker=maker reviewer=reviewer application={map} after={state.Version.Revision} seq={approved.Sequence} mapping={trace.Mapping} evidence={trace.EvidenceHash} decision={trace.Decision} ack={done}");
                }
                if(total==201)
                {
                    Denied(()=>feed.Read(state.Version,0),"IncompleteOrStale");
                    Denied(()=>feed.Step(k with {Company=2}),"Forbidden");
                    Denied(()=>new BatchFeed(data,Principal("72")).Status(k),"Forbidden");
                    Denied(()=>new BatchFeed(data,Principal() with {Tenant="T2"}).Status(k),"Forbidden");
                    Denied(()=>feed.Status(k with {Consumer="other"}),"Forbidden");
                }
                if(total==10001)
                {
                    Exec(main,"CREATE TRIGGER c02_break BEFORE INSERT ON std_c02_line FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='page fault'");
                    try {feed.Step(k);throw new Exception("missed fault");}
                    catch(MySqlException ex) when(ex.Number==1644){Check(feed.Status(k).Governed==200,"rollback");Pass("page fault rollback at 200");}
                    finally {Exec(main,"DROP TRIGGER c02_break");}
                }
                while(!state.Complete) state=feed.Step(k);
                Check(state.Governed==total && feed.Step(k)==state,"governance replay");
                Console.WriteLine($"GOVERN total={total} ms={timer.ElapsedMilliseconds}");
                var v=state.Version;
                timer.Restart();
                int cursor=0,adopted=0,rejected=0,pending=0,pages=0;
                do
                {
                    var page=feed.Read(v,cursor);
                    var decisions=Decide(page);
                    if(total==200 && decisions.Any(x=>x.Decision=="Adopted"))
                    {
                        int at=Array.FindIndex(decisions,x=>x.Decision=="Adopted");
                        decisions[at]=new(decisions[at].Sequence,"Rejected","BindingMismatch");
                    }
                    if(total==201 && cursor==0)
                    {
                        Denied(()=>feed.Read(v,0,201),"Page");
                        Denied(()=>feed.Confirm(page with {Proof="other"},decisions),"Proof");
                        var gap=feed.Read(v,200);
                        Denied(()=>feed.Confirm(gap,Decide(gap)),"Gap");
                    }
                    cursor=feed.Confirm(page,decisions);
                    if(pages++==0)
                    {
                        Check(feed.Confirm(page,decisions)==cursor,"replay");
                        if(total==10001) {feed=new(data,Principal());cursor=feed.Status(k).Acknowledged;Pass("consumer restart at "+cursor);}
                    }
                    adopted+=decisions.Count(d=>d.Decision=="Adopted");
                    rejected+=decisions.Count(d=>d.Decision=="Rejected");
                    pending+=decisions.Count(d=>d.Decision=="Pending");
                } while(cursor<v.Total);
                Check(cursor==total && adopted+rejected==1 && pending==total-1,"adoption");
                Check(feed.Results(v,0).Length==Math.Min(200,total),"results");
                if(total==200)
                {
                    var reject=feed.Results(v,0).Single(x=>x.Decision=="Rejected");
                    Check(feed.Trace(v,reject.Sequence).Reason=="BindingMismatch","rejection trace");
                    Check(feed.Results(v,0).Any(x=>x.Reason=="MissingMapping"),"missing mapping");
                    Pass("rejection trace + missing mapping pending");
                }
                Console.WriteLine($"ADOPT total={total} pages={pages} adopted={adopted} pending={pending} rejected={rejected} ms={timer.ElapsedMilliseconds} replayAdded=0 peak={Process.GetCurrentProcess().PeakWorkingSet64}");
                if(big)
                {
                    Tables(ods,main,batch);
                    Pass("reasons "+S(main,$"""
                        SELECT GROUP_CONCAT(CONCAT(why,'=',n) ORDER BY why) FROM
                         (SELECT COALESCE(l.reason,'Ready') why,COUNT(*) n FROM std_c02_batch b
                          JOIN std_c02_line l ON l.job=b.id WHERE b.batch={batch} AND b.source='Nanda'
                          GROUP BY l.reason) t
                        """));
                }
            }
            var old=feed.Status(k);
            Change(reviewer,new("Expire",map,"retire",At:DateTime.UtcNow.AddMinutes(1).ToString("yyyy-MM-ddTHH:mm:ssZ")));
            Denied(()=>feed.Read(old.Version,0),"StaleOrMissing");
            Check(feed.Trace(old.Version,1) is {Decision:"Pending",EvidenceHash.Length:64},"historical trace");
            Pass("historical pending reason and raw hash retained");
            Pass("retired mapping fences old revision");
            Exec(main,"INSERT INTO int_nd_task(org_id,alias_name,kind,state,period_sec,due_at,actor) VALUES(71,'Nanda','segment','Queued',0,UTC_TIMESTAMP(6),5)");
            try
            {
                await dispatch.Next("Nanda",p.Fingerprint,1,async (key,round,roster,permit,pulse,token)=>{
                    await session.Run(key,round,p,roster,_=>throw new Exception("unexpected permit"),x=>{
                        Exec(main,"UPDATE int_nd_policy SET enabled=0 WHERE alias_name='Nanda'");
                        pulse();
                    },token);
                },default);
                throw new Exception("revoked accepted");
            }
            catch(Reject ex) when(ex.Message=="Revoked")
            {
                Check(S(ods,"SELECT published FROM ods_control")==k.Batch,"revoked changed head");
                Pass("center live policy revoke leaves head unchanged");
            }
            foreach(var (connection,name) in new[]{(main,"main"),(ods,"ods")})
            {
                try { Exec(connection,FileSql(name+".down"));throw new Exception("populated down"); }
                catch(MySqlException ex) when(ex.Number==3819) {Pass(name+" populated rollback blocked");}
            }
            Exec(ods,"UPDATE ods_control SET stopped=1");
            Pass("pipeline");
            return 0;
        }
        catch(Exception ex)
        {
            Console.WriteLine(ex is MySqlException m?"MySQL."+m.Number+" "+(m.Number is 1064 or 1054 or 1146 or 1644 or 1267?m.Message:""):
                ex is Reject or InvalidDataException?ex.Message:ex.GetType().Name);
            Console.WriteLine(ex.StackTrace);
            return 1;
        }
        finally {MySqlConnection.ClearAllPools();}
    }
    static FeedDecision[] Decide(FeedPage p)=>p.Items.Select(x=>new FeedDecision(x.Sequence,
        x.Status=="Ready"?"Adopted":"Pending",x.Fact.Reason)).ToArray();

    static void Tables(MySqlConnection ods,MySqlConnection main,long batch)
    {
        using var cmd=new MySqlCommand($"""
            SELECT a.obj,a.n,b.n,c.n FROM (SELECT obj,SUM(n) n FROM ods_part WHERE run_id={batch} GROUP BY obj) a
            JOIN (SELECT obj,COUNT(*) n FROM ods_item WHERE run_id={batch} GROUP BY obj) b USING(obj)
            JOIN (SELECT obj,COUNT(*) n FROM ods_c02_rows WHERE run_id={batch} GROUP BY obj) c USING(obj)
            """,ods);
        using var r=cmd.ExecuteReader();
        int tables=0;
        while(r.Read())
        {
            var name=r.GetString(0);
            int n=Large.GetValueOrDefault(name,1);
            var counts=S(main,$"""
                SELECT CONCAT_WS(',',COUNT(*),SUM(decision='Adopted'),SUM(decision='Pending'),SUM(decision='Rejected'))
                FROM std_c02_batch b JOIN std_c02_line l ON b.id=l.job JOIN std_c02_receipt a ON a.job=b.id AND a.seq=l.seq
                WHERE b.batch={batch} AND b.source='Nanda' AND l.obj='{name}'
                """);
            Check(r.GetInt32(1)==n && r.GetInt32(2)==n && r.GetInt32(3)==n && counts.Split(',')[0]==n.ToString(),name);
            Console.WriteLine($"TABLE,{name},{n},{r[1]},{r[2]},{r[3]},{counts}");
            tables++;
        }
        Check(tables==40,"tables");
    }
}
