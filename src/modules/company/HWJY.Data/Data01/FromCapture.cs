using HWJY.Data.Contracts.Data01;
using System.Globalization;

namespace HWJY.Data.Data01;

// Provision exactly one mapping authority per source. The D01 adapter is only for a dedicated source
// whose product keys are not maintained by the G1 paired-product mapping service.
public sealed record CaptureScope(string Tenant,string Org,string Instance,string Alias,int Company);

public sealed partial class Governance
{
    private Batch FromCapture(Scope scope,long round,CaptureScope c)
    {
        Need(data.Runtime.Local && scope.Tenant==c.Tenant && scope.Org==c.Org && round>0,"Forbidden");
        var profile=data.Settings.Sources.Single(x=>x.Alias==c.Alias);
        Need(profile.Company==c.Company && profile.Instance==c.Instance && profile.Objects is [{Name:"Product"}]
            && profile.Strategy=="GovernanceOnly","Authority");
        using var ods=data.Ods();
        var released=ods.Read("""
            SELECT r.published_at, w.inputs FROM int_run r JOIN int_source_object o ON o.id=r.source_object_id
            JOIN int_projection_work w ON w.projector_id=o.projector_id AND w.scope_version_id=r.id
            WHERE r.id=@p0 AND r.round_id=r.id AND o.source_instance_id=@p1 AND r.scope_key=@p2
              AND o.projector_id=@p3 AND o.enabled=1 AND r.state='Published' AND r.published_at<=UTC_TIMESTAMP(6)
              AND w.projector_version=1 AND w.mapping_version=0 AND w.subject_key='FULL'
            """,r=>(At:r.GetDateTime(0),Inputs:r.GetString(1)),round,c.Instance,c.Company.ToString(),c.Alias)
            .SingleOrDefault();
        if(released.Inputs==null) throw new Reject("Unpublished");
        var publication=new PublishedReader(data).Restore(c.Alias,round,released.Inputs);
        var lines=publication.Rows("Product").Select(row=>{
            Need(row.Field("company")==c.Company.ToString() && row.Field("delete")!="1","WrongOrg");
            return new Line(row.SourceId,row.Field("pcode")!,row.Id.ToString(),row.Field("document")!,
                row.Field("spec")!,row.Field("unit")!,decimal.Parse(row.Field("qty")!,CultureInfo.InvariantCulture),
                DateTimeOffset.ParseExact(row.Field("at")!,"yyyy-MM-ddTHH:mm:sszzz",CultureInfo.InvariantCulture),c.Org,
                Fields:new(){["sourceObject"]=row.ObjectId.ToString(),["company"]=c.Company.ToString(),
                    ["origin"]=row.Origin.ToString(),["sourceKey"]=row.Key});
        }).ToArray();
        return new(round,"Nanda",c.Instance,"Product","G1-"+round,
            DateTime.SpecifyKind(released.At,DateTimeKind.Utc),Hash(Encode(lines)),lines);
    }
}
