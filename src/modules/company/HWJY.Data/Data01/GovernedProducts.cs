using HWJY.Data.Contracts;
using MySqlConnector;

namespace HWJY.Data.Data01;

// Only published, currently visible projections. No ODS or staging grants are needed here.
public sealed class GovernedProducts : IGovernedProducts
{
    public AdoptionFact[] Load(string tenant,string org,string instance,string company,long batch)
    {
        string Setting(string key)=>Environment.GetEnvironmentVariable("HWJY_FEED_"+key)??throw new Reject("FeedDisabled");
        if(Environment.GetEnvironmentVariable("HWJY_INTEGRATION")!="split-review-v1" ||
            Environment.GetEnvironmentVariable("HWJY_FORMAL_PROFILE")!=null ||
            !uint.TryParse(Setting("PORT"),out var port) || port is <46000 or >47000 ||
            !Guid.TryParse(Setting("UUID"),out var uuid)) throw new Reject("FeedScope");
        var cs=new MySqlConnectionStringBuilder { Server="127.0.0.1",Port=port,Database="data01_main",
            UserID="feed_reader",Password=Setting("DB"),SslMode=MySqlSslMode.Required,ConnectionTimeout=3 };
        using var connection=new MySqlConnection(cs.ConnectionString);
        connection.Open();
        using var db=new Sql(connection);
        if(db.Number("SELECT @@server_uuid=@p0 AND DATABASE()='data01_main' AND SUBSTRING_INDEX(CURRENT_USER(),'@',1)='feed_reader'",uuid.ToString())!=1)
            throw new Reject("FeedInstance");
        return db.Read("""
            SELECT f.input_line->>'$.fields.sourceObject',f.input_line->>'$.fields.sourceKey',f.row_key,
                   f.revision,f.original_version,f.input_line->>'$.code',f.standard_id,f.map_version,f.unit_version,
                   f.output_line->>'$.standardUnit',f.output_line->>'$.quantity',f.reason,a.result_ref
              FROM std_d01_fact f JOIN std_projection_applied a ON a.projector_id='D01' AND a.visible=1
               AND a.scope_version_id=f.batch AND a.mapping_version=f.revision AND a.projector_version=1 AND a.subject_key='FULL'
             WHERE f.tenant=@p0 AND f.org=@p1 AND f.instance=@p2 AND f.batch=@p3 AND f.source='Nanda'
               AND f.object_type='Product' AND f.input_line->>'$.fields.company'=@p4
               AND f.original_version=CONCAT('G1-',f.batch) AND a.result_ref=a.inputs->>'$.digest'
             ORDER BY f.observation_no LIMIT 201
            """,r=>new AdoptionFact(tenant,org,instance,company,r.GetString(0),r.GetString(1),r.GetString(2),
                batch.ToString(),r.GetInt64(3).ToString(),r.GetString(4),r.GetString(5),Sql.Optional(r,6),
                Sql.Optional(r,7),Sql.Optional(r,8),Sql.Optional(r,9),
                decimal.TryParse(Sql.Optional(r,10),System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.InvariantCulture,out var qty)?qty:null,Sql.Optional(r,11),r.GetString(12)),
                tenant,org,instance,batch,company).ToArray();
    }
}
