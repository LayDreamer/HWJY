using System.Diagnostics;
using HWJY.Collector.Core;
using HWJY.Data;
using HWJY.Data.Contracts;
using HWJY.Data.Data01;
using MySqlConnector;

internal static partial class Lab
{
    // Synthetic D01 output contract, not a manufacturing or stock transaction.
    static void Products(MySqlConnection db,LocalData data)
    {
        var feed=new BatchFeed(data,Principal());
        foreach(string consumer in new[]{"marketing","planning"})
            foreach(string role in new[]{"run","read","adopt","products"})
                Exec(db,$"INSERT INTO int_c02_access VALUES('T1','71',1,'Nanda','product-proof','{consumer}','reader','{role}')");
        Exec(db,"CREATE TEMPORARY TABLE seq02(i int PRIMARY KEY);INSERT INTO seq02 VALUES(1)");
        for(int i=1;i<=20001;i*=2)
            Exec(db,$"CREATE TEMPORARY TABLE next02 AS SELECT i+{i} AS i FROM seq02;INSERT INTO seq02 SELECT i FROM next02;DROP TEMPORARY TABLE next02");
        int batch=9000;
        foreach(int total in new[]{199,200,201,10001,20001})
        {
            batch++;
            var key=new FeedKey("Nanda","product-proof",1,batch.ToString(),"marketing",true);
            string digest=Digests.Hash("projection-"+total);
            Exec(db,$"""
                INSERT INTO std_d01_fact(tenant,org,batch,revision,observation_no,source,instance,object_type,row_key,
                    doc,original_version,published_at,standard_id,map_version,unit_version,reason,input_line,output_line)
                SELECT 'T1','71',{batch},2,i,'Nanda','product-proof','Product',CAST(i AS CHAR),CONCAT('SIM-',i),
                  'G1-{batch}',UTC_TIMESTAMP(6),'SKU1',1,2,NULL,
                  JSON_OBJECT('code','0001','fields',JSON_OBJECT('sourceObject','717','sourceKey',CONCAT('sim-',i),'company','1')),
                  JSON_OBJECT('quantity',12,'standardUnit','瓶') FROM seq02 WHERE i<={total};
                INSERT INTO std_projection_applied(projector_id,scope_version_id,projector_version,mapping_version,
                  subject_key,applied_at,result_ref,inputs,publish_seq,visible)
                VALUES('D01',{batch},1,2,'FULL',UTC_TIMESTAMP(6),'{digest}',
                  JSON_OBJECT('tenant','T1','org','71','version','G1-{batch}','digest','{digest}','declared',{total}),{batch},1);
                """);
            var sw=Stopwatch.StartNew();
            var state=feed.Step(key);
            while(!state.Complete) state=feed.Step(key);
            IBatchFeed consumer=feed;
            var v=state.Version;
            int after=0,pages=0;
            while(after<total)
            {
                var page=consumer.Read(v,after);
                Check(page.Items.All(x=>x.Status=="Ready" && x.Fact.ObjectId=="717" && x.Fact.Unit=="瓶" &&
                    x.Fact.UnitVersion=="2" && x.Fact.Quantity==12 && x.Fact.Code=="0001" && x.Fact.Mapping=="1"),"wire");
                var decisions=Decide(page);
                after=consumer.Confirm(page,decisions);
                if(pages++==0 && total==201)
                {
                    var other=consumer.Status(key with {Consumer="planning"});
                    Check(other.Acknowledged==0 && consumer.Results(other.Version,0).Length==0,"consumer");
                    Denied(()=>consumer.Confirm(page with {Version=other.Version},decisions),"Proof");
                    var changed=decisions.ToArray();
                    changed[0]=new(1,"Rejected","Changed");
                    Denied(()=>consumer.Confirm(page,changed),"ReplayConflict");
                    var race=Task.WhenAll(Enumerable.Range(0,2).Select(_=>Task.Run(()=>consumer.Confirm(page,decisions))));
                    Check(race.GetAwaiter().GetResult().All(x=>x==after),"replay race");
                    Pass("consumer isolation + concurrent identical replay");
                }
                Check(consumer.Results(v,page.After).SequenceEqual(decisions),"results");
            }
            Check(after==total && consumer.Status(key).Acknowledged==total,"consumer complete");
            Pass($"D01 synthetic projection total={total} pages={pages} adopted={after} units=12 bottles per line ms={sw.ElapsedMilliseconds}");
            Exec(db,$"UPDATE std_projection_applied SET visible=0 WHERE scope_version_id={batch}");
            Denied(()=>consumer.Read(v,0),"Unpublished");
        }
    }
}
