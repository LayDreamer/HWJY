using System.Globalization;
using System.Text;
using System.Text.Json;
using HWJY.Data.Contracts;
using Scope = HWJY.Data.Contracts.Data01.Scope;

namespace HWJY.Data.Data01;

public sealed partial class Governance
{
    // A single explicitly labelled local fixture. No assumptions about real Sheet types,
    // transaction timestamps, approval semantics or sales documents.
    public void ProjectReleasedSample(Scope actor,FeedVersion source)
    {
        Permit(actor,"run");
        var k=source.Key;
        Need(data.Runtime.Local && data.Runtime.TargetPrefix=="collect02" && data.Settings.Main=="collect02_main"
             && data.Settings.Org.ToString()==actor.Org && k is {Source:"Nanda",Company:1,Projected:false}
             && actor.Grants.Contains("products") && source.Total is >0 and <=200,"Isolation");
        var batch=long.Parse(k.Batch,CultureInfo.InvariantCulture);
        var feed=new BatchFeed(data,actor);
        var page=feed.Read(source,0);
        using var ods=data.Ods();
        var stamp=ods.Read("""
            SELECT published_at FROM int_c02_release WHERE org=@p0 AND company=1 AND instance=@p1
              AND batch=@p2 AND digest=@p3 AND total=@p4
            """,r=>DateTime.SpecifyKind(r.GetDateTime(0),DateTimeKind.Utc),actor.Org,k.Instance,batch,source.Digest,source.Total).Single();
        var evidence=new Dictionary<string,string>();
        JsonElement Read(string name,string? pk=null)
        {
            var row=page.Items.Single(x=>x.Object==name && (pk==null || x.Fact.SourceKey==pk));
            var trace=feed.Trace(source,row.Sequence);
            var body=ods.Read("SELECT body FROM ods_c02_rows WHERE run_id=@p0 AND obj=@p1 AND pk=@p2",
                r=>Encoding.UTF8.GetString((byte[])r[0]),batch,name,trace.SourceKey).Single();
            var fields=JsonSerializer.Deserialize<JsonElement>(body).GetProperty("v");
            Need(Hash(body)==trace.EvidenceHash && fields.GetProperty("id").ToString()==trace.SourceKey &&
                 fields.GetProperty("company_id").GetInt32()==k.Company,"PublicationDrift");
            evidence[name]=trace.SourceKey+"/"+trace.EvidenceHash;
            return fields;
        }
        var sheet=Read("Sheet");
        var item=Read("SheetItem");
        var productId=sheet.GetProperty("product_id").ToString();
        var product=Read("Product",productId);
        var qty=sheet.GetProperty("count").GetInt32();
        var doc=sheet.GetProperty("sorder").GetString()!;
        Need(sheet.GetProperty("type").GetString()=="DATA02_TEST" && sheet.GetProperty("status").GetString()=="finish"
            && item.GetProperty("sheet_id").ToString()==sheet.GetProperty("id").ToString()
            && item.GetProperty("product_id").ToString()==productId && product.GetProperty("delete").GetInt32()==0
            && item.GetProperty("count").GetInt32()==qty && qty>0 && Valid(doc),"Fixture");
        var at=DateTimeOffset.ParseExact(sheet.GetProperty("io_time").GetString()!,"yyyy-MM-dd HH:mm:ss",
            CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal);
        evidence["sourceObject"]="717";
        evidence["sourceKey"]=doc;
        evidence["company"]="1";
        evidence["lot"]=item.GetProperty("batchno").GetString()!;
        var line=new Line(productId,product.GetProperty("pcode").GetString()!,item.GetProperty("id").ToString(),doc,
            product.GetProperty("spec").GetString()!,sheet.GetProperty("unit").GetString()!,qty,at,actor.Org,Fields:evidence);
        var b=new Batch(batch,k.Source,k.Instance,"Product","G1-"+batch,stamp,source.Digest,[line]);
        data.Transact(db=>{
            var rev=Lock(db,actor);
            Need(rev.ToString()==source.Revision && db.Number("""
                SELECT COUNT(*) FROM int_c02_access WHERE tenant=@p0 AND org=@p1 AND company=1 AND source='Nanda'
                AND instance=@p2 AND actor=@p3 AND consumer='Marketing' AND capability IN ('run','products') FOR SHARE
                """,actor.Tenant,actor.Org,k.Instance,actor.Actor)==2,"Forbidden");
            Need(db.Number("""
                SELECT COUNT(*) FROM int_nd_task t JOIN int_nd_policy p ON p.alias_name=t.alias_name AND p.org_id=t.org_id
                WHERE t.run_id=@p0 AND t.kind='segment' AND t.alias_name='Nanda' AND t.state='Done' AND p.enabled=1
                  AND p.revision=t.policy_revision AND p.company_id=1 AND p.instance_name=@p1 AND t.org_id=@p2 FOR SHARE
                """,batch,k.Instance,actor.Org)==1,"Forbidden");
            var previous=db.Number("""
                SELECT COUNT(*) FROM std_projection_applied WHERE projector_id='D01' AND scope_version_id=@p0
                  AND mapping_version=@p1 AND subject_key='FULL' AND visible=1 AND result_ref=@p2
                  AND inputs->>'$.producer'='data02-sheet' AND inputs->>'$.instance'=@p3
                  AND inputs->>'$.tenant'=@p4 AND inputs->>'$.org'=@p5
                """,batch,rev,b.Digest,b.Instance,actor.Tenant,actor.Org);
            if(previous==1) return false;
            Apply(db,actor,b,rev);
            db.Write("""
                INSERT INTO std_projection_applied(projector_id,scope_version_id,projector_version,mapping_version,
                subject_key,applied_at,result_ref,inputs,publish_seq,visible)
                VALUES('D01',@p0,1,@p1,'FULL',UTC_TIMESTAMP(6),@p2,@p3,@p0,1)
                """,batch,rev,b.Digest,Encode(new {actor.Tenant,actor.Org,b.Digest,actor.Actor,b.Version,
                    b.Instance,declared=1,producer="data02-sheet"}));
            return true;
        });
    }
}
