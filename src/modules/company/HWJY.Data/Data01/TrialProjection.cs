using HWJY.Data.Contracts.Data01;
namespace HWJY.Data.Data01;

public sealed partial class Governance
{
    // Only the isolated synthetic producer may supply these business vouchers.
    public sealed record Voucher(int Seq,string Product,string Code,string Spec,string Unit,decimal Quantity,string Document,DateTimeOffset Occurred);
    public void ProjectTrial(Scope actor,string instance,long batch,int declared,string digest,Voucher[] rows)
    {
        Permit(actor,"run");
        Need(data.Runtime.Local && data.Runtime.TargetPrefix=="collect02" && data.Settings.Main=="collect02_main"
             && data.Settings.Org.ToString()==actor.Org && actor.Grants.Contains("products") &&
             Valid(instance) && batch>0 && declared>0 && rows.Length==declared && Hash(Encode(rows))==digest,"Incomplete");
        var now=DateTime.UtcNow;
        Need(rows.Select((v,n)=>v.Seq==n+1 && v.Quantity>0 && Valid(v.Document) && Valid(v.Unit)
            && v.Occurred<=now).All(x=>x) && rows.Select(x=>x.Document).Distinct().Count()==declared,"InvalidVoucher");
        var lines=rows.Select(v=>new Line(v.Product,v.Code,v.Seq.ToString(),v.Document,v.Spec,v.Unit,v.Quantity,
            v.Occurred,actor.Org,Fields:new(){["sourceObject"]="717",["sourceKey"]=v.Document,["company"]="1"})).ToArray();
        var b=new Batch(batch,"Nanda",instance,"Product","G1-"+batch,now,digest,lines);
        data.Transact(db=>{
            var rev=Lock(db,actor);
            Need(rev>=0 && db.Number("""
                SELECT COUNT(*) FROM int_c02_access WHERE tenant=@p0 AND org=@p1 AND company=1 AND source='Nanda'
                AND instance=@p2 AND actor=@p3 AND consumer='Marketing' AND capability IN ('run','products') FOR SHARE
                """,actor.Tenant,actor.Org,instance,actor.Actor)==2,"Forbidden");
            Apply(db,actor,b,rev);
            db.Write("""
                INSERT INTO std_projection_applied(projector_id,scope_version_id,projector_version,mapping_version,
                subject_key,applied_at,result_ref,inputs,publish_seq,visible)
                VALUES('D01',@p0,1,@p1,'FULL',@p2,@p3,@p4,@p0,1)
                """,batch,rev,now,digest,Encode(new Ticket(actor.Tenant,actor.Org,digest,actor.Actor,b.Version,declared)));
            return true;
        });
    }
}
