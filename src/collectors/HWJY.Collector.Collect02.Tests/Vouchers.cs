using System.Text.Json;
using System.Security.Cryptography;
using HWJY.Data;
using HWJY.Data.Contracts;
using HWJY.Data.Data01;
using HWJY.Marketing.Stocktake;
using MySqlConnector;

internal static partial class Lab
{
    static void Vouchers(MySqlConnection src,MySqlConnection main,LocalData data,string instance,FeedVersion release)
    {
        Exec(src,"""
            CREATE TABLE hwjy_g103_source.TrialVoucher (seq int PRIMARY KEY,product varchar(20),code varchar(20),
                spec varchar(20),unit varchar(20),qty int,doc varchar(32),occurred datetime);
            GRANT SELECT ON hwjy_g103_source.TrialVoucher TO 'nd_read'@'%';
            INSERT INTO hwjy_g103_source.TrialVoucher VALUES(1,'1','S1','B12','箱',1,'V1','2026-01-01');
            """);
        for(int n=1;n<=20001;n*=2)
            Exec(src,$"INSERT INTO hwjy_g103_source.TrialVoucher SELECT seq+{n},product,code,spec,unit,qty,CONCAT('V',seq+{n}),occurred FROM hwjy_g103_source.TrialVoucher");
        using var reader=Open(true);
        foreach(var grant in new[]{"read","products","adopt","run","audit"})
            Exec(main,$"INSERT INTO int_c02_access VALUES('T1','71',1,'Nanda','{instance}','Marketing','reader','{grant}')");
        var secret=Guid.NewGuid().ToString("N");
        Exec(main,$"""
            CREATE DATABASE i02_mkt;
            CREATE TABLE i02_mkt.mkt_link_scope(binding varchar(32) PRIMARY KEY);
            INSERT INTO i02_mkt.mkt_link_scope VALUES('trial');
            CREATE USER 'i02_mkt'@'%' IDENTIFIED BY '{secret}' REQUIRE SSL;
            USE i02_mkt;
            {FileSql("adoption")}
            INSERT INTO mkt_link_feed VALUES('trial','T1','71','{instance}','1','717','SKU1',1);
            GRANT SELECT,INSERT,UPDATE(digest) ON i02_mkt.mkt_link_adoption TO 'i02_mkt'@'%';
            USE collect02_main;
            """);
        using var local=new MySqlConnection(new MySqlConnectionStringBuilder{
            Server="127.0.0.1",Port=uint.Parse(Env("ODS")),UserID="i02_mkt",Password=secret,Database="i02_mkt",
            SslMode=MySqlSslMode.Required,Pooling=false}.ConnectionString);
        local.Open();
        Check(S(local,"SELECT @@hostname")==Env("ODS_HOST"),"marketing instance");
        var scope=Principal() with {Grants=["read","products","run","audit","adopt"]};
        var g=new Governance(data);
        var feed=new BatchFeed(data,scope);
        var adapter=new CollectPages(feed);
        var binding=new FeedBinding("T1","71",instance,"1","717","SKU1","S1");
        var published=long.Parse(release.Key.Batch);
        g.ProjectReleasedSample(scope,release);
        g.ProjectReleasedSample(scope,release);
        var projected=feed.Step(CollectPages.Key(binding.Key(published)));
        Check(projected.Complete && projected.Version.Digest==release.Digest && projected.Version.Total==1,"release");
        for(var attempt=0;attempt<2;attempt++)
        {
            BatchAdoption.Consume(adapter,binding,published,0,release.Revision,release.Digest,(page,decisions)=>{
                var fact=page.Items.Single().Fact;
                Check(fact.SourceKey=="D02-1" && fact.Quantity==12 && fact.Unit=="瓶" && fact.Digest==release.Digest &&
                    fact.Mapping!=null && fact.UnitVersion!=null && decisions.Single().DecisionCode=="Adopted","released conversion");
                using var tx=local.BeginTransaction();
                IntegrationService.PersistPage(new Session(tx),"trial","SKU1",71,Guid.NewGuid(),published,binding,
                    [fact],page,decisions,[]);
                tx.Commit();
            });
        }
        var t=feed.Trace(projected.Version,1);
        Check(t.Decision=="Adopted" && t.SourceKey=="D02-1" && feed.Status(projected.Version.Key).Acknowledged==1 &&
            S(local,$"SELECT COUNT(*) FROM mkt_link_adoption WHERE payload->>'$.fact.Batch'='{published}'")=="1","release balance");
        var sourcePage=feed.Read(release,0);
        foreach(var row in sourcePage.Items.Where(x=>x.Object is "Sheet" or "SheetItem" || x.Object=="Product" && x.Fact.SourceKey=="1"))
        {
            var original=feed.Trace(release,row.Sequence);
            Check(S(main,$"SELECT input_line->>'$.fields.{row.Object}' FROM std_d01_fact WHERE batch={published}")==
                original.SourceKey+"/"+original.EvidenceHash,"release evidence");
            Pass($"source {row.Object} sequence={row.Sequence} evidence={original.EvidenceHash}");
        }
        Pass($"MARKETING batch={published} digest={release.Digest} document={t.SourceKey} revision={release.Revision} evidence={t.EvidenceHash} 1 box -> 12 bottles adopted=1 ack=1 replayAdded=0");
        int batch=10000;
        foreach(var total in new[]{199,200,201,10001,20001})
        {
            batch++;
            var rows=new List<Governance.Voucher>();
            using(var tx=reader.BeginTransaction(System.Data.IsolationLevel.RepeatableRead))
            {
                while(rows.Count<total)
                {
                    using var command=new MySqlCommand($"SELECT * FROM hwjy_g103_source.TrialVoucher WHERE seq>{rows.Count} AND seq<={total} ORDER BY seq LIMIT 500",reader,tx);
                    using var result=command.ExecuteReader();
                    var before=rows.Count;
                    while(result.Read()) rows.Add(new(result.GetInt32(0),result.GetString(1),result.GetString(2),
                        result.GetString(3),result.GetString(4),result.GetInt32(5),result.GetString(6),
                        new DateTimeOffset(result.GetDateTime(7),TimeSpan.Zero)));
                    Check(rows.Count>before,"source gap");
                }
                tx.Commit();
            }
            var digest=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(rows,JsonSerializerOptions.Web)));
            Denied(()=>g.ProjectTrial(scope,instance,batch,total+1,digest,rows.ToArray()),"Incomplete");
            g.ProjectTrial(scope,instance,batch,total,digest,rows.ToArray());
            var key=CollectPages.Key(binding.Key(batch));
            var progress=feed.Step(key);
            if(!progress.Complete) Denied(()=>feed.Read(progress.Version,0),"IncompleteOrStale");
            while(!progress.Complete) progress=feed.Step(key);
            var v=progress.Version;
            int offset=0,duplicates=0,pages=0;
            void Commit(ProductPage page,Decision[] decisions)
            {
                Check(page.Items.All(row=>row.Fact.Quantity==12 && row.Fact.SourceKey=="V"+row.Sequence)
                    && decisions.All(d=>d.DecisionCode=="Adopted"),"converted facts");
                using var tx=local.BeginTransaction();
                IntegrationService.PersistPage(new Session(tx),"trial","SKU1",71,Guid.NewGuid(),batch,binding,
                    page.Items.Select(row=>row.Fact).ToArray(),page,decisions,[]);
                tx.Commit();
            }
            ProductPage Consume(Action<ProductPage,Decision[]> save)=>BatchAdoption.Consume(adapter,binding,batch,offset,v.Revision,v.Digest,save);
            while(offset<total)
            {
                if(offset==200)
                {
                    try {Consume((p,d)=>{Commit(p,d);throw new IOException();});throw new Exception("disconnect");}
                    catch(IOException){Check(feed.Status(key).Acknowledged==offset,"cursor moved");}
                    duplicates+=Math.Min(200,total-offset);
                }
                var result=Consume(Commit);
                if(offset==0){Consume(Commit);duplicates+=result.Items.Length;}
                offset=result.Next;pages++;
            }
            Check(feed.Status(key).Acknowledged==total && feed.Trace(v,total) is {Decision:"Adopted"} trace &&
                trace.SourceKey=="V"+total && S(local,$"SELECT COUNT(*) FROM mkt_link_adoption WHERE payload->>'$.fact.Batch'='{batch}'")==total.ToString(),"balanced");
            Pass($"VOUCHER total={total} pages={pages} adopted={offset} rejected=0 pending=0 duplicate={duplicates} addedByReplay=0 last=V{total}");
        }
    }
}
