using System.Text.Json;
using HWJY.Data.Contracts.Data01;
namespace HWJY.Data.Data01;

public sealed partial class Governance
{
    public Page Query(Scope scope,Filter input,bool export=false)
    {
        var s=scope;
        var q=input;
        Permit(s,export?"export":"read");
        Need(typeof(Filter).GetProperties().Where(p=>p.PropertyType==typeof(string)).All(p=>p.GetValue(q) is string {Length:<=128}),"Filter");
        Need(q.Page is >=1 and <=100000 && q.Size is >=1 and <=100 && q.Search.Length<=96,"Page");
        using var db=q.View is "jobs" or "batches"?data.Ods(true):data.Main();
        var args=new List<object?>{s.Tenant,s.Org};
        string Bind(object v){args.Add(v);return "@p"+(args.Count-1);}
        var where=" WHERE tenant=@p0 AND org=@p1";
        string select;
        var order=" ORDER BY id DESC";
        string search;
        void Eq(string expr,string v){if(!string.IsNullOrEmpty(v)) where+=" AND "+expr+"="+Bind(v);}
        void Period(string expr)
        {
            if(q.From!="") where+=" AND "+expr+">="+Bind(Time(q.From));
            if(q.Until!="") where+=" AND "+expr+"<"+Bind(Time(q.Until));
        }
        switch(q.View)
        {
            case "duplicates":case "objects":case "mappings":case "units":case "fields":case "merge":case "approval":case "resolve":case "suggest":
                var kind=q.View switch {"objects" or "duplicates"=>"Object","units"=>"Unit","fields"=>"Field","merge"=>"Merge",_=>"Mapping"};
                select="id,kind,state,target,maker,reviewer,revision,spec FROM mdm_d01_rule";
                search="spec";
                if(q.View=="duplicates")where+="""
                     AND EXISTS(SELECT 1 FROM mdm_d01_rule o WHERE o.tenant=@p0 AND o.org=@p1
                     AND o.kind='Object' AND o.target<>mdm_d01_rule.target AND o.state='Approved'
                     AND o.spec->>'$.objectType'=mdm_d01_rule.spec->>'$.objectType'
                     AND o.spec->>'$.name'=mdm_d01_rule.spec->>'$.name')
                    """;
                if(q.View=="approval") Eq("state","Pending"); else Eq("kind",kind);
                Eq("target",q.Target);Eq("state",q.State);Eq("revision",q.Revision);
                Eq("spec->>'$.source'",q.Source);Eq("spec->>'$.instance'",q.Instance);Eq("spec->>'$.objectType'",q.ObjectType);
                Eq("spec->>'$.key'",q.Key);Eq("spec->>'$.code'",q.Code);Eq("spec->>'$.unit'",q.Unit);Eq("spec->>'$.spec'",q.Spec);
                if(q.View=="resolve") Need(Valid(q.Key)&&Valid(q.Source)&&Valid(q.Instance)&&Valid(q.ObjectType)&&q.At!="","Scope");
                if(q.View=="suggest") Need(Valid(q.Code)&&Valid(q.ObjectType),"Candidate");
                if(q.At!="" || q.View=="suggest")
                {
                    var at=Bind(q.At==""?DateTime.UtcNow:Time(q.At));
                    where+=" AND state='Approved' AND valid_from<="+at+" AND valid_to>"+at;
                    if(kind=="Mapping") where+="""
                         AND EXISTS(SELECT 1 FROM mdm_d01_rule o WHERE o.tenant=@p0 AND o.org=@p1
                         AND o.kind='Object' AND o.target=mdm_d01_rule.target AND o.state='Approved'
                         AND o.spec->>'$.objectType'=mdm_d01_rule.spec->>'$.objectType'
                        """+" AND o.valid_from<="+at+" AND o.valid_to>"+at+")";
                }
                break;
            case "facts":case "history":case "trace":
                select="""
                    id,source,instance,object_type,row_key,doc,batch,original_version,revision,standard_id,map_version,
                    unit_version,reason,issue_id,occurred_at,published_at,executed_at,output_line,
                    JSON_REMOVE(input_line,'$.fields') AS input_line FROM std_d01_fact f
                    """;
                if(q.View=="facts") where+=" AND EXISTS(SELECT 1 FROM std_projection_applied a WHERE a.projector_id='D01' AND a.visible=1 AND a.scope_version_id=f.batch AND a.mapping_version=f.revision)";
                search="CONCAT_WS(' ',source,instance,row_key,doc,standard_id,reason,original_version)";
                Eq("source",q.Source);Eq("instance",q.Instance);Eq("object_type",q.ObjectType);Eq("row_key",q.Key);
                if(q.At!="")Eq("occurred_at",Time(q.At).ToString("yyyy-MM-dd HH:mm:ss.ffffff"));
                Eq("batch",q.Batch);Eq("standard_id",q.Target);Eq("original_version",q.Version);Eq("revision",q.Revision);
                Eq("doc",q.Document);Eq("issue_id",q.Issue);Eq("unit_version",q.UnitVersion);Eq("map_version",q.MapVersion);
                Eq("input_line->>'$.original'",q.Original);Eq("input_line->>'$.code'",q.Code);
                if(q.Published!="")Eq("published_at",Time(q.Published).ToString("yyyy-MM-dd HH:mm:ss.ffffff"));
                Period("occurred_at");
                if(q.State=="Valid")where+=" AND reason IS NULL";
                else if(q.State=="Exception")where+=" AND reason IS NOT NULL";
                else Eq("reason",q.State);
                break;
            case "issues":
                select="""
                    i.id,i.state,i.reason_code,i.detected_scope_version_id,i.observation_id,c.first_fact,c.latest_fact,c.severity,
                    c.handler,c.tested_fact,c.last_action,i.evidence_ref,f.row_key,f.source,f.instance,f.object_type,f.batch,f.revision FROM dq_d01_case c
                    JOIN dq_issue i ON i.id=c.issue_id JOIN std_d01_fact f ON c.latest_fact=f.id
                    """;
                where=" WHERE c.tenant=@p0 AND c.org=@p1";order=" ORDER BY i.id DESC";
                Eq("i.state",q.State);Eq("f.row_key",q.Key);Eq("f.source",q.Source);Eq("f.batch",q.Batch);
                search="CONCAT_WS(' ',i.reason_code,c.handler,f.row_key,c.severity,i.state)";
                break;
            case "jobs":
                select="id,scope_version_id AS batch,state,attempt_no,mapping_version AS revision,confirmed_at,inputs->>'$.actor' AS actor FROM int_projection_work";
                where=" WHERE projector_id='D01' AND inputs->>'$.tenant'=@p0 AND inputs->>'$.org'=@p1";
                Eq("scope_version_id",q.Batch);Eq("state",q.State);search="CONCAT_WS(' ',state,scope_version_id)";
                break;
            case "batches":
                select="id,source,instance,object_type,source_version,published_at,declared,state FROM lab_publication";
                where+=" AND state='Published' AND published_at<=UTC_TIMESTAMP(6) AND declared=JSON_LENGTH(payload) AND digest=UPPER(SHA2(payload,256))";
                Eq("source",q.Source);Eq("instance",q.Instance);Eq("object_type",q.ObjectType);Eq("id",q.Batch);
                Period("published_at");search="CONCAT_WS(' ',id,source,instance,object_type,source_version)";
                break;
            case "checks":
                select="""
                    id,batch,revision,summary,maker,reviewer,created_at FROM std_d01_check
                    """;
                Eq("batch",q.Batch);Eq("revision",q.Revision);Period("created_at");
                Eq("IF(reviewer IS NULL,'Pending','Reviewed')",q.State);
                if(q.Source!=""||q.Instance!=""||q.ObjectType!="")
                {
                    where+=" AND EXISTS(SELECT 1 FROM std_d01_fact f WHERE f.batch=std_d01_check.batch AND f.tenant=@p0 AND f.org=@p1";
                    Eq("f.source",q.Source);Eq("f.instance",q.Instance);Eq("f.object_type",q.ObjectType);where+=")";
                }
                search="CONCAT_WS(' ',batch,maker,reviewer)";
                break;
            case "audit":
                select="id,actor,action,ref_id,evidence,at_utc,request_id,result FROM std_d01_audit";
                search="CONCAT_WS(' ',action,actor,ref_id,evidence)";Eq("ref_id",q.Key);Period("at_utc");break;
            default:throw new Reject("View");
        }
        Eq(q.View=="issues"?"i.id":"id",q.Id);
        if(q.Search!="") where+=" AND LOCATE("+Bind(q.Search)+","+search+")>0";
        var from=select[select.IndexOf(" FROM ",StringComparison.Ordinal)..];
        var count=(int)db.Number("SELECT COUNT(*)"+from+where,args.ToArray());
        var rows=db.Read<object>("SELECT "+select+where+order+" LIMIT "+Bind(q.Size)+" OFFSET "+Bind((q.Page-1)*q.Size),r=>{
            Dictionary<string,object?> row=new();
            for(int i=0;i<r.FieldCount;i++)
            {
                var key=r.GetName(i);
                row[key]=r.IsDBNull(i)?null:key is "spec" or "input_line" or "output_line" or "summary" or "result" ?
                    JsonSerializer.Deserialize<JsonElement>(r.GetString(i)):
                    r.GetValue(i) is DateTime dt?DateTime.SpecifyKind(dt,DateTimeKind.Utc).ToString("O"):Sql.Optional(r,i);
            }
            return row;
        },args.ToArray());
        return new Page(count,rows.ToArray(),DateTime.UtcNow.ToString("O"));
    }
}
