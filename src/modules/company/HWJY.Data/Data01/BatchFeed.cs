using System.Globalization;
using System.Text;
using System.Text.Json;
using HWJY.Data.Contracts;
using HWJY.Data.Contracts.Data01;
using Scope = HWJY.Data.Contracts.Data01.Scope;
using static HWJY.Data.Data01.Governance;

namespace HWJY.Data.Data01;

public sealed partial class BatchFeed(LocalData data,Scope scope) : IBatchFeed
{
    private sealed record Header(int Total,string Digest,DateTime At);
    private sealed record State(long Id,FeedProgress Progress,string? Obj,long? Pk);
    private sealed record Raw(string Obj,long Pk,string Body,string Hash,string? Reason);
    private sealed record Line(string Obj,long Pk,string Key,string Hash,string? Code,string? Issue,string Fields,string? Identity);
    private object[] Key(FeedKey k)=>[scope.Tenant,scope.Org,k.Company,k.Source,k.Instance,k.Batch,k.Consumer,scope.Actor];
    private void Authorize(Sql db,FeedKey k,string capability)
    {
        Need(data.Runtime.Local && data.Runtime.TargetPrefix=="collect02" &&
             k.Source is "Nanda" or "ETS" or "NC" or "EAS" or "OA" &&
             long.TryParse(k.Batch,out long id) && id>0 && id.ToString()==k.Batch &&
             Valid(k.Instance) && k.Company>0 && Valid(k.Consumer) && Valid(scope.Actor) &&
             Valid(scope.Org) && Valid(scope.Tenant) && scope.Grants.Contains(capability),"Forbidden");
        if(k.Projected)
            Need(k.Source=="Nanda" && db.Number("""
                SELECT COUNT(*) FROM int_c02_access WHERE tenant=@p0 AND org=@p1 AND company=@p2
                AND source=@p3 AND instance=@p4 AND consumer=@p6 AND actor=@p7 AND capability='products' FOR SHARE
                """,Key(k))==1,"Forbidden");
        Need(db.Number("""
            SELECT COUNT(*) FROM int_c02_access WHERE tenant=@p0 AND org=@p1 AND company=@p2
            AND source=@p3 AND instance=@p4 AND consumer=@p6 AND actor=@p7 AND capability=@p8 FOR SHARE
            """,[..Key(k),capability])==1,"Forbidden");
        if(k.Source=="Nanda" && !k.Projected)
            Need(db.Number("""
                SELECT COUNT(*) FROM int_nd_task t JOIN int_nd_policy p ON p.alias_name=t.alias_name AND p.org_id=t.org_id
                WHERE t.run_id=@p5 AND t.kind='segment' AND t.alias_name=@p3 AND t.state='Done' AND p.enabled=1
                  AND p.revision=t.policy_revision AND p.company_id=@p2 AND p.instance_name=@p4 AND t.org_id=@p1 FOR SHARE
                """,Key(k))==1,"Forbidden");
        if(k.Source!="Nanda")
            Need(db.Number("""
                SELECT COUNT(*) FROM int_nd_task t JOIN int_nd_policy p ON p.alias_name=t.alias_name AND p.org_id=t.org_id
                WHERE t.id=@p5 AND t.kind='offline' AND t.alias_name=@p3 AND t.state='Done' AND p.enabled=1
                  AND p.revision=t.policy_revision AND p.company_id=@p2 AND p.instance_name=@p4 AND t.org_id=@p8 FOR SHARE
                """,[..Key(k),data.Settings.Org])==1,"Forbidden");
    }
    private Header Release(Sql ods,FeedKey k)
    {
        var sql=k.Source=="Nanda" ? """
            SELECT total,digest,published_at FROM int_c02_release WHERE org=@p1 AND company=@p2 AND instance=@p4 AND batch=@p5
            """ : """
            SELECT total,digest,published_at FROM ods_c02_file WHERE org=@p1 AND company=@p2 AND source=@p3
              AND instance=@p4 AND batch=@p5 AND published_at IS NOT NULL
            """;
        return ods.Read(sql,r=>new Header(r.GetInt32(0),r.GetString(1),r.GetDateTime(2)),Key(k)).SingleOrDefault()
            ??throw new Reject("Unpublished");
    }
    private State Get(Sql db,FeedKey k,string action,Header? start=null,bool lockScope=false)
    {
        Authorize(db,k,action);
        var rev=db.Read("SELECT revision FROM mdm_d01_scope WHERE tenant=@p0 AND org=@p1"+(lockScope?" FOR UPDATE":" FOR SHARE"),
            r=>r.GetInt64(0),scope.Tenant,scope.Org).SingleOrDefault(-1);
        Need(rev>=0,"Forbidden");
        if(start!=null)
            db.Write("""
                INSERT INTO std_c02_batch(tenant,org,company,source,instance,batch,revision,total,digest,published_at,projected)
                VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p8,@p9,@p10,@p11,@p12) ON DUPLICATE KEY UPDATE id=id
                """,[..Key(k),rev,start.Total,start.Digest,start.At,k.Projected]);
        var state=db.Read("""
            SELECT b.id,b.total,b.digest,b.done,b.complete,b.last_obj,b.last_pk,
                (SELECT ack FROM std_c02_cursor WHERE job=b.id AND consumer=@p6)
            FROM std_c02_batch b WHERE tenant=@p0 AND org=@p1 AND company=@p2 AND source=@p3 AND instance=@p4
              AND batch=@p5 AND revision=@p8 AND projected=@p9
            """+(lockScope?" FOR UPDATE":" FOR SHARE"),r=>new State(r.GetInt64(0),
                new(new(k,rev.ToString(),r.GetString(2),r.GetInt32(1)),r.GetInt32(3),r.IsDBNull(7)?0:r.GetInt32(7),r.GetBoolean(4)),
                Sql.Optional(r,5),r.IsDBNull(6)?null:r.GetInt64(6)),[..Key(k),rev,k.Projected]).SingleOrDefault()??throw new Reject("StaleOrMissing");
        if(k.Projected)
        {
            var active=ProductHeader(db,k,rev);
            Need(active.Total==state.Progress.Version.Total && active.Digest==state.Progress.Version.Digest,"ProjectionDrift");
        }
        if(start!=null) Need(start.Total==state.Progress.Version.Total && start.Digest==state.Progress.Version.Digest,"PublicationDrift");
        return state;
    }
    public FeedProgress Status(FeedKey k)=>data.Transact(db=>Get(db,k,"read").Progress);
    private Line Parse(FeedKey k,Raw raw)
    {
        Need(Hash(raw.Body)==raw.Hash,"Digest");
        string key=raw.Pk.ToString(CultureInfo.InvariantCulture);
        try
        {
            using var doc=JsonDocument.Parse(raw.Body);
            var obj=doc.RootElement;
            if(k.Source!="Nanda")
            {
                var binding=obj.GetProperty("Scope");
                Need(binding.GetProperty("Instance").GetString()==k.Instance && binding.GetProperty("Org").GetString()==scope.Org &&
                    binding.GetProperty("Source").GetString()?.ToUpperInvariant()==k.Source &&
                    binding.GetProperty("Company").GetInt32()==k.Company && obj.GetProperty("Object").GetString()==raw.Obj,"WrongScope");
                key=obj.GetProperty("Id").GetString()!+"/"+obj.GetProperty("Version").GetInt32();
                var mapped=FileFields(k.Source,raw.Obj,obj);
                return new(raw.Obj,raw.Pk,key,raw.Hash,null,raw.Reason??mapped.Reason,mapped.Fields,null);
            }
            var v=obj.GetProperty("v");
            Need(v.GetProperty("id").GetInt64()==raw.Pk,"WrongKey");
            foreach(var field in new[]{"company_id","companyID","roster"})
                if(v.TryGetProperty(field,out var co) && co.GetInt32()!=k.Company) throw new Reject("WrongCompany");
            string? issue=(v.TryGetProperty("delete",out var del)||v.TryGetProperty("del_flag",out del)) && del.ToString()=="1"?"DeletionReview":null;
            string? code=null, identity=null;
            if(raw.Obj=="Product")
            {
                code=v.GetProperty("pcode").ToString();
                if(!Valid(code)) { issue="InvalidCode"; code=null; }
                else if(issue==null) identity=Hash(Encode(new[]{"Mapping","Nanda",k.Instance,"Product",key}));
            }
            else issue??=Evidence.Contains(raw.Obj)?"EvidenceOnly":"PendingReview";
            var fields=Evidence.Contains(raw.Obj)?Encode(new {source=raw.Obj,id=key}):
                Encode(v.EnumerateObject().Where(x=>AllowedFields.Contains(x.Name)).ToDictionary(x=>x.Name,x=>x.Value));
            return new(raw.Obj,raw.Pk,key,raw.Hash,code,issue,fields,identity);
        }
        catch(Exception ex) when(ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or Reject)
        { return new(raw.Obj,raw.Pk,key,raw.Hash,null,"InvalidSourceRow","{}",null); }
    }
    public FeedProgress Step(FeedKey k,CancellationToken ct=default)
    {
        ct.ThrowIfCancellationRequested();
        if(k.Projected) return ProductStep(k,ct);
        using(var check=data.Main()) Authorize(check,k,"run");
        using var ods=data.Ods();
        var h=Release(ods,k);
        var start=data.Transact(db=>Get(db,k,"run",h,true));
        if(start.Progress.Complete) return start.Progress;
        string query=k.Source=="Nanda"?"""
            SELECT obj,pk,body,HEX(h),NULL FROM ods_c02_rows WHERE run_id=@p5
             AND (obj>@p8 OR (obj=@p8 AND pk>@p9)) ORDER BY obj,pk LIMIT 201
            """:"""
            SELECT obj,seq,body,UPPER(SHA2(body,256)),reason FROM ods_c02_offline
            WHERE source=@p3 AND instance=@p4 AND company=@p2 AND org=@p1 AND batch=@p5 AND seq>@p9
            ORDER BY seq LIMIT 201
            """;
        var raw=ods.Read(query,r=>new Raw(r.GetString(0),r.GetInt64(1),Encoding.UTF8.GetString((byte[])r[2]),
            r.GetString(3),Sql.Optional(r,4)),[..Key(k),start.Obj??"",start.Pk??0]);
        int offset=start.Progress.Governed;
        Need(raw.Count==Math.Min(201,h.Total-offset),"Incomplete");
        var page=raw.Take(200).Select(x=>Parse(k,x)).ToArray();
        return data.Transact(db=>{
            var current=Get(db,k,"run",null,true);
            Need(current.Id==start.Id,"RevisionDrift");
            if(current.Progress.Governed!=offset || current.Progress.Complete) return current.Progress;
            ct.ThrowIfCancellationRequested();
            if(page.Length!=0)
            {
                int written=db.Write("""
                    INSERT INTO std_c02_line(job,seq,obj,pk,native_key,raw_hash,code,standard_id,mapping,reason,fields_json)
                    SELECT @p0,@p1+j.pos,j.obj,j.pk,j.nativeKey,j.h,j.code,
                      IF(o.id IS NULL,NULL,m.target),IF(o.id IS NULL,NULL,m.revision),
                      COALESCE(j.issue,IF(o.id IS NULL,'MissingMapping',NULL)),j.fieldsDoc
                    FROM JSON_TABLE(@p2,'$[*]' COLUMNS(pos FOR ORDINALITY,obj varchar(64) PATH '$.obj',
                      pk bigint PATH '$.pk',nativeKey varchar(256) PATH '$.key',h char(64) PATH '$.hash',
                      code varchar(100) PATH '$.code',issue varchar(512) PATH '$.issue',fieldsDoc longtext PATH '$.fields',
                      mapKey char(64) PATH '$.identity')) j
                    LEFT JOIN mdm_d01_rule m ON m.tenant=@p3 AND m.org=@p4 AND m.kind='Mapping'
                      AND m.identity_key=j.mapKey AND m.state='Approved' AND m.valid_from<=@p5 AND m.valid_to>@p5
                      AND m.spec->>'$.code'=j.code AND m.reviewer<>m.maker
                      AND COALESCE(m.spec->>'$.spec','') IN ('',JSON_UNQUOTE(JSON_EXTRACT(j.fieldsDoc,'$.spec')))
                    LEFT JOIN mdm_d01_rule o ON o.tenant=m.tenant AND o.org=m.org AND o.kind='Object' AND o.target=m.target
                      AND o.spec->>'$.objectType'='Product' AND o.state='Approved' AND o.valid_from<=@p5 AND o.valid_to>@p5
                    """,start.Id,offset,Encode(page),scope.Tenant,scope.Org,h.At);
                Need(written==page.Length,"Incomplete");
            }
            ct.ThrowIfCancellationRequested();
            int done=offset+page.Length;
            db.Write("UPDATE std_c02_batch SET done=@p1,complete=@p2,last_obj=@p3,last_pk=@p4 WHERE id=@p0",
                start.Id,done,done==h.Total,page.LastOrDefault()?.Obj,page.LastOrDefault()?.Pk);
            return start.Progress with { Governed=done,Complete=done==h.Total };
        });
    }

    private static void Check(State state,FeedVersion version,int after,int size)
    {
        Need(state.Progress.Complete && state.Progress.Version==version,"IncompleteOrStale");
        Need(size is >=1 and <=200 && after>=0 && after<=version.Total,"Page");
    }
    private FeedPage Load(Sql db,State state,FeedVersion v,int after,int size)
    {
        Check(state,v,after,size);
        var k=v.Key;
        var items=db.Read("""
            SELECT seq,obj,native_key,pk,code,standard_id,mapping,reason,
              fields_json->>'$.objectId',fields_json->>'$.rowId',fields_json->>'$.unitVersion',
              fields_json->>'$.unit',fields_json->>'$.quantity' FROM std_c02_line
            WHERE job=@p0 AND seq>@p1 ORDER BY seq LIMIT @p2
            """,r=>new FeedLine(r.GetInt32(0),r.GetString(1),r.IsDBNull(7)?"Ready":"Pending",
              new(scope.Tenant,scope.Org,k.Instance,k.Company.ToString(),Sql.Optional(r,8)??r.GetString(1),r.GetString(2),
                 Sql.Optional(r,9)??r.GetInt64(3).ToString(),k.Batch,v.Revision,(k.Projected?"G1":k.Source)+"-"+k.Batch,
                 Sql.Optional(r,4)??"",Sql.Optional(r,5),Sql.Optional(r,6),Sql.Optional(r,10),Sql.Optional(r,11),
                 decimal.TryParse(Sql.Optional(r,12),NumberStyles.Number,CultureInfo.InvariantCulture,out var qty)?qty:null,
                 Sql.Optional(r,7),v.Digest)),state.Id,after,size).ToArray();
        Need(items.Length==Math.Min(size,v.Total-after) && items.Select((x,i)=>x.Sequence==after+i+1).All(x=>x),"Gap");
        return new(v,after,after+items.Length,items,Hash(Encode(new {v,after,items})));
    }
    public FeedPage Read(FeedVersion v,int after,int size=200)=>
        data.Transact(db=>Load(db,Get(db,v.Key,"read"),v,after,size));
    public int Confirm(FeedPage page,FeedDecision[] decisions)=>data.Transact(db=>{
        var v=page.Version;
        // Shared locks pin governance, grants and publication. Serialize only the
        // consumer cursor. The receipt user needs no write grant on master data.
        var state=Get(db,v.Key,"adopt");
        db.Write("""
            INSERT INTO std_c02_cursor(job,consumer,ack) VALUES(@p0,@p1,0)
            ON DUPLICATE KEY UPDATE ack=ack
            """,state.Id,v.Key.Consumer);
        var acknowledged=db.Number("SELECT ack FROM std_c02_cursor WHERE job=@p0 AND consumer=@p1 FOR UPDATE",
            state.Id,v.Key.Consumer);
        state=state with { Progress=state.Progress with { Acknowledged=checked((int)acknowledged) } };
        var expected=Load(db,state,v,page.After,page.Items.Length);
        Need(page.Proof==expected.Proof && page.Next==expected.Next && Encode(page.Items)==Encode(expected.Items)
            && decisions.Length==expected.Items.Length,"Proof");
        for(int i=0;i<decisions.Length;i++)
        {
            var d=decisions[i]; var row=expected.Items[i];
            Need(d.Sequence==row.Sequence && (d.Decision switch {
                "Adopted"=>row.Status=="Ready" && d.Reason==null,
                "Pending"=>row.Status=="Pending" && d.Reason==row.Fact.Reason,
                "Rejected"=>row.Status=="Ready" && Valid(d.Reason),
                _=>false}),"Decision");
        }
        var consumer=v.Key.Consumer;
        var hash=Hash(Encode(new {page.Proof,decisions}));
        if(page.After<state.Progress.Acknowledged)
        {
            Need(db.Number("""
                SELECT COUNT(*) FROM std_c02_receipt WHERE job=@p0 AND consumer=@p1 AND seq>@p2 AND seq<=@p3 AND request_hash=@p4
                """,state.Id,consumer,page.After,page.Next,hash)==decisions.Length,"ReplayConflict");
            return page.Next;
        }
        Need(page.After==state.Progress.Acknowledged,"Gap");
        db.Write("""
            INSERT INTO std_c02_receipt(job,consumer,seq,actor,decision,reason,request_hash)
            SELECT @p0,@p1,j.seq,@p2,j.decision,j.reason,@p3 FROM JSON_TABLE(@p4,'$[*]' COLUMNS(
              seq int PATH '$.sequence',decision varchar(16) PATH '$.decision',reason varchar(512) PATH '$.reason')) j
            """,state.Id,consumer,scope.Actor,hash,Encode(decisions));
        db.Write("""
            INSERT INTO std_c02_cursor VALUES(@p0,@p1,@p2) ON DUPLICATE KEY UPDATE ack=@p2
            """,state.Id,consumer,page.Next);
        return page.Next;
    });
    public FeedDecision[] Results(FeedVersion v,int after,int size=200)=>data.Transact(db=>{
        var state=Get(db,v.Key,"read");
        Check(state,v,after,size);
        return db.Read("""
            SELECT seq,decision,reason FROM std_c02_receipt WHERE job=@p0 AND consumer=@p1 AND seq>@p2 ORDER BY seq LIMIT @p3
            """,r=>new FeedDecision(r.GetInt32(0),r.GetString(1),Sql.Optional(r,2)),state.Id,v.Key.Consumer,after,size).ToArray();
    });

    // Read-only historical evidence is independent of permission to adopt an old revision.
    public FeedTrace Trace(FeedVersion v,int sequence)=>data.Transact(db=>{
        Authorize(db,v.Key,"audit");
        Need(sequence>0 && sequence<=v.Total,"Page");
        return db.Read("""
            SELECT l.obj,l.native_key,l.raw_hash,l.mapping,l.reason,r.decision,r.reason,r.recorded_at
            FROM std_c02_batch b JOIN std_c02_line l ON l.job=b.id
            LEFT JOIN std_c02_receipt r ON r.job=l.job AND r.seq=l.seq AND r.consumer=@p6
            WHERE b.tenant=@p0 AND b.org=@p1 AND b.company=@p2 AND b.source=@p3 AND b.instance=@p4
              AND b.batch=@p5 AND b.projected=@p8 AND b.revision=@p9 AND b.digest=@p10 AND b.complete=1
              AND b.total=@p11 AND l.seq=@p12
            """,r=>new FeedTrace(r.GetString(0),r.GetString(1),r.GetString(2),Sql.Optional(r,3),
                Sql.Optional(r,4),Sql.Optional(r,5),Sql.Optional(r,6),Sql.Utc(r,7)),
            [..Key(v.Key),v.Key.Projected,v.Revision,v.Digest,v.Total,sequence]).SingleOrDefault()??throw new Reject("Missing");
    });
}
