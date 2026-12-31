using HWJY.Data.Contracts;

namespace HWJY.Data;

// For G1-owned Product relationships there is no D01 mapping fallback.
public sealed class PublishedProducts(LocalData data) : IPublishedProducts
{
    public IReadOnlyList<PublishedItem> Read(string org,string alias,long round,long revision)
    {
        var profile=data.Settings.Sources.Single(p=>p.Alias==alias && p.Objects.Any(o=>o.Name=="Product"));
        if(profile.Strategy=="GovernanceOnly" || !data.Runtime.Local || org!=data.Settings.Org.ToString() || revision<=0 || round<=0)
            throw new InvalidOperationException("G1.Scope");
        using var main=data.Main();
        string Inputs()=>main.Read("""
            SELECT inputs FROM std_projection_applied WHERE projector_id=@p0 AND scope_version_id=@p1
              AND mapping_version=@p2 AND projector_version=1 AND subject_key='FULL' AND visible=1
              AND publish_seq=(SELECT MAX(publish_seq) FROM std_projection_applied WHERE projector_id=@p0 AND visible=1)
            """,r=>r.GetString(0),alias,round,revision).Single();
        var frozen=Inputs();
        var pub=new PublishedReader(data).Restore(alias,round,frozen);
        var result=new List<PublishedItem>();
        foreach(var row in pub.Rows("Product"))
        {
            var code=row.Field("pcode");
            if(row.Change=="AbsentObserved" || row.Field("delete")=="1" || string.IsNullOrWhiteSpace(code))
                throw new InvalidOperationException("G1.InvalidProduct");
            var map=main.Read("""
                SELECT m.product_id,m.mapping_version FROM mdm_product_mapping m
                JOIN mdm_product p ON p.id=m.product_id AND p.org_id=@p3
                WHERE source_object_id=@p0 AND BINARY source_key=@p1 AND mapping_version<=@p2
                AND valid_from<=UTC_TIMESTAMP(6) AND (valid_to IS NULL OR valid_to>UTC_TIMESTAMP(6))
                AND m.approved_by>0 AND m.evidence_ref<>''
                """,r=>(Product:r.GetInt64(0),Version:r.GetInt64(1)),row.ObjectId,row.Key,revision,data.Settings.Org).Single();
            result.Add(new(alias,profile.Instance.ToString(),profile.Company.ToString(),row.ObjectId.ToString(),
                row.SourceId,round.ToString(),row.Id.ToString(),row.Key,map.Product.ToString(),map.Version.ToString(),
                org,code,row.ObservedAt,HWJY.Collector.Core.Digests.Hash(frozen)));
        }
        if(Inputs()!=frozen || Projector.Revision(main)!=revision) throw new InvalidOperationException("G1.Stale");
        return result;
    }
}
