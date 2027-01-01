using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using FreeSql;
using HWJY.Data.Governance;
using Hwjy.Public;
using Hwjy.Messaging;
using Hwjy.Messaging.Contracts;
using MySqlConnector;

public static class NdDelivery
{
static string Sha(string s)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();
static void Require(bool ok){if(!ok)throw new InvalidDataException();}

public static async Task Process(MySqlConnection from,MySqlConnection to,JsonElement scope,Action<string> report)
{
    var job=scope.GetProperty("job").GetString()!;
    var org=scope.GetProperty("org").GetInt64();
    report("Published");
    var rows=new List<(ProductSource Source,string Json,string Hash)>();
    NdBatch? batch=null;
    using(var cmd=new MySqlCommand("""
        SELECT p.id,p.profile,p.row_count,p.added,p.changed,p.published_at,p.content_digest,p.typed_payload,p.digest,
         p.scope_key,p.schema_digest,p.source_key FROM nd_published p JOIN int_projection_work w
         ON w.scope_version_id=p.id AND w.projector_id='NdProduct' AND w.subject_key='FULL'
         AND w.mapping_version=1 AND w.projector_version=1 AND w.inputs->>'$.Product'=CAST(p.id AS CHAR)
         WHERE schedule_key=@job ORDER BY CAST(SUBSTRING_INDEX(source_key,':',-1) AS SIGNED) LIMIT 5001
        """,from)){
        cmd.Parameters.AddWithValue("@job",job);using var r=cmd.ExecuteReader();
        while(r.Read()){
            using var parsed=JsonDocument.Parse(r.GetString(7));
            var raw=parsed.RootElement.GetProperty("v").Deserialize<ProductSource>()!;
            var profile=JsonDocument.Parse(r.GetString(1)).RootElement;
            Require(profile.GetProperty("contract").GetString()=="ProductLocalOnly-v1" &&
                profile.GetProperty("sourceDigest").GetString()==scope.GetProperty("digest").GetString() &&
                profile.GetProperty("job").GetString()==job && profile.GetProperty("count").GetInt32()==r.GetInt32(2) &&
                r.GetString(9)==scope.GetProperty("company").ToString() && r.GetString(10)==scope.GetProperty("schema").GetString() &&
                raw.company_id.ToString()==r.GetString(9)&&r.GetString(11)=="i:"+raw.id);
            batch??=new(job,org,"Nanda-Product-Dev",raw.company_id,r.GetInt64(0),
                profile.GetProperty("start").GetDateTimeOffset().UtcDateTime,profile.GetProperty("end").GetDateTimeOffset().UtcDateTime,
                r.GetDateTime(5),r.GetInt32(2),r.GetInt32(3),r.GetInt32(4),r.GetString(6),[]);
            rows.Add((raw,r.GetString(7),r.GetString(8)));
        }
    }
    if(batch==null || rows.Count!=batch.Expected || rows.Any(x=>Sha(x.Json)!=x.Hash) ||
        Sha(string.Concat(rows.Chunk(64).Select(a=>Sha(string.Concat(a.Select(r=>r.Hash))))))!=batch.Digest)throw new InvalidDataException();
    batch=batch with {Rows=rows.ToArray()};
    report("Outbox");
    using var db=new FreeSqlBuilder().UseConnectionString(DataType.MySql,to.ConnectionString).Build();
    var store=new MessageStore(db,new MessagingOptions{LeaseMs=120000});
    var id="product-"+job;
    var message=new Message(id,"NdProductPublished",1,batch.Instance,job,JsonSerializer.Serialize(new {job,batch.Digest,org}),job);
    using(var guard=new MySqlCommand("SELECT GET_LOCK('nd-product-local',10)",to))Require(Convert.ToInt32(guard.ExecuteScalar())==1);
    using(var check=new MySqlCommand("SELECT payload FROM pub_outbox WHERE event_anchor=@id",to)){
        check.Parameters.AddWithValue("@id",id);
        var payload=check.ExecuteScalar();
        if(payload==null){
            using var unit=db.CreateUnitOfWork();unit.GetOrBeginTransaction();
            store.Append(unit,message,"NdCatalog");unit.Commit();
        }else Require((string)payload==message.Payload);
    }
    report("Consume");
    foreach(var lease in store.Claim("nd-"+Guid.NewGuid().ToString("N"),1)){
        Require(lease.Message==message);
        try{
            var handler=new Apply(batch);
            Require(await store.CompleteAsync(lease,handler,CancellationToken.None));
            Require(!await store.CompleteAsync(lease,handler,CancellationToken.None));
            Console.WriteLine("G2 committed and duplicate ignored");
        }catch{store.Fail(lease,Failure.Transient);throw;}
    }
    report("Reconcile");
    using(var check=new MySqlCommand("""
      SELECT COUNT(*),SUM(m.status='Adopted'),SUM(m.status='Pending'),SUM(m.status='Archived'),SUM(m.status='Rejected'),
      SUM(m.status='Adopted' AND (p.Id IS NULL OR u.Id IS NULL))
      FROM mdm_nd_run r JOIN mdm_nd_mapping m ON r.job=m.job AND m.org=r.org
      JOIN pub_inbox i ON i.event_id=@id AND i.consumer_key='NdCatalog'
      JOIN pub_outbox o ON o.event_anchor=i.event_id AND o.status='Succeeded'
      LEFT JOIN pub_catalog_item p ON p.Id=m.item AND p.Kind='product' AND p.OrgId=m.org AND p.Enabled AND NOT p.IsDeleted
      LEFT JOIN pub_catalog_item u ON u.Id=p.UnitId AND u.OrgId=m.org AND u.Kind='unit' AND u.Enabled AND NOT u.IsDeleted
      WHERE r.digest=@digest AND r.job=@job
      """,to)){
        check.Parameters.AddWithValue("@id",id);check.Parameters.AddWithValue("@job",job);check.Parameters.AddWithValue("@digest",batch.Digest);
        using var r=check.ExecuteReader();Require(r.Read()&&r.GetInt32(0)==rows.Count&&r.GetInt32(5)==0);
        Console.WriteLine($"job {job} governed {r[0]} adopted {r[1]} pending {r[2]} archived {r[3]} rejected {r[4]} broken {r[5]}");
    }
    report("Receipt");
    using var ack=new MySqlCommand("""
      UPDATE int_projection_work SET state='Confirmed',confirmed_at=COALESCE(confirmed_at,UTC_TIMESTAMP(6))
      WHERE scope_version_id=@run AND projector_id='NdProduct' AND state IN ('Pending','Confirmed')
      """,from);
    ack.Parameters.AddWithValue("@run",batch.Run);Require(ack.ExecuteNonQuery()==1);
    Console.WriteLine("ODS receipt confirmed");
}
sealed class Apply(NdBatch batch):ILocalConsumer
{
    public string Key=>"NdCatalog";
    public bool Supports(string type,int version)=>type=="NdProductPublished" && version==1;
    public Task ApplyAsync(IUnitOfWork unit,Message message,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        new NdProducts().Project(unit.GetOrBeginTransaction()!,batch,new CatalogIntake());
        return Task.CompletedTask;
    }
}

}
