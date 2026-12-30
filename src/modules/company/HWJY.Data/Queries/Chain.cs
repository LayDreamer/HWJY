using HWJY.Data.Contracts;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace HWJY.Data;

public partial class NandaService
{
    [HttpPost]
    public Task<PathResult> ChainAsync([FromBody] PathInput input)=>Request((q,_)=>q.Chain(input));
}

internal sealed partial class Queries
{
    private record Edge(string From,string Left,string To,string Right,bool Candidate=false);
    private static readonly Edge[] Edges=[
        new("Product","company_id","Company","id"),new("Product","catgory_id","Catgory","id"),
        new("Distributer","company_id","Company","id"),new("Distributer","dcatgory_id","DCatgory","id"),
        new("Product","id","PTask","product_id"),new("PTask","line_id","Line","id"),
        new("PTask","id","CodeRelation","ptask_id"),new("CodeRelation","code","SheetDetail","code",true),
        new("SheetDetail","sheet_id","Sheet","id"),new("Sheet","from_id","Company","id"),
        new("Sheet","to_id","Distributer","company_b_id",true),new("Sheet","user_id","User","id"),
        new("Sheet","id","SheetItem","sheet_id"),new("Product","id","Stock","product_id"),
        new("Stock","product_id","StockItem","product_id"),new("StockItem","product_id,batchno","StockDetail","product_id,batchno"),
        new("Product","id","Sails","product_id"),new("Sails","id","SailsPolicy","sails_id"),
        new("SailsPolicy","prize_id","Prize","id"),new("SailsPolicy","sails_id,prize_id","RateDistPlan","sails_id,prize_id"),
        new("Sails","id","SailsScanLog","awardSailsID"),new("SailsScanLog","code","Winner","code",true),
        new("Winner","code","wx_mch_pay_log","code",true),new("Winner","code,prize_id","FailCodeRecords","code,prize_id",true),
        new("Winner","id,code,prize_id","t_activity_exchange_record","winner_id,code,prize_id"),
        new("t_activity_exchange_record","shop_id","t_activity_order","shop_id",true),
        new("t_activity_exchange_record","code,prize_id","t_activity_order_item","code,prize_id",true),
        new("t_activity_order_item","order_id","t_activity_order","id"),
        new("Winner","point_id","Point","id"),new("Winner","id","WriteOffDetail","winner_id"),
        new("Point","id","WriteOffItem","point_id"),new("t_activity_user","id","t_activity_writeoff_channel","activity_user_id"),
        new("t_activity_writeoff_channel","channel_id","t_activity_channel","id")
    ];
    private record Vertex(EvidenceNode Node,Dictionary<string,string?> Fields)
    {
        public string? Key(string names)
        {
            var parts=names.Split(',').Select(k=>Fields.GetValueOrDefault(k)).ToArray();
            return parts.Any(string.IsNullOrEmpty)?null:JsonSerializer.Serialize(parts);
        }
    }

    internal PathResult Chain(PathInput input)
    {
        using var db=data.Main();
        using var ods=data.Ods();
        Guard.Page(input.Page,input.Size);
        Guard.Text(input.Key,120,true);
        var root=Scope(db,"chain",input.Source);
        if(!root.Objects.Any(o=>o.Name==input.Table && o.Budget==null)) throw new UnauthorizedAccessException();
        var profiles=data.Settings.Sources.Where(p=>data.Managed(p.Alias) && p.Company==root.Company && data.Runtime.Family(p)==data.Runtime.Family(root)).ToArray();
        if(input.Page>1 && input.Versions==null) throw new InvalidOperationException("G1.Stale");
        if(input.Versions!=null && input.Versions.Count!=profiles.Length) throw new InvalidOperationException("G1.Stale");
        var versions=new Dictionary<string,string>();
        var rows=new Dictionary<string,List<Vertex>>();
        foreach(var p in profiles)
        {
            Scope(db,"chain",p.Alias);
            Scope(db,"browse",p.Alias);
            long? chosen=input.Versions==null?null:Guard.Id(input.Versions.GetValueOrDefault(p.Alias));
            var version=db.Number("""
                SELECT scope_version_id FROM std_projection_applied WHERE projector_id=@p0 AND subject_key='FULL'
                 AND visible=1 AND (@p1 IS NULL OR scope_version_id=@p1) ORDER BY publish_seq DESC LIMIT 1
                """,p.Alias,chosen);
            var published=ods.Read("""
                SELECT r.published_at FROM int_run r JOIN int_source_object o ON r.source_object_id=o.id
                 WHERE r.id=@p0 AND r.state='Published' AND r.scope_key=@p1 AND o.source_instance_id=@p2
                """,r=>Sql.Utc(r,0)!,version,p.Company.ToString(),p.Instance).SingleOrDefault()
                ?? throw new InvalidOperationException("G1.Stale");
            versions[p.Alias]=version.ToString();
            var set=db.Read("""
                SELECT f.object_id,f.row_id,f.fields_json,f.observed_at,
                (SELECT MAX(e.revision) FROM mdm_nd_link l JOIN mdm_nd_effect e ON e.application=l.id WHERE l.org_id=f.org_id AND l.object_id=f.object_id
                 AND l.row_id=f.row_id AND l.valid_from<=a.applied_at AND (l.valid_to IS NULL OR l.valid_to>a.applied_at))
                FROM v_nd_fact f JOIN std_projection_applied a ON a.scope_version_id=f.scope_version_id AND a.projector_id=@p2
                 AND a.subject_key='FULL' AND a.visible=1
                WHERE f.org_id=@p0 AND f.scope_version_id=@p1 ORDER BY f.object_id,f.row_id LIMIT @p3
                """,r=>new Vertex(new(p.Instance,p.Company.ToString(),p.Objects.Single(o=>o.Id==r.GetInt64(0)).Name,
                    r.GetInt64(1).ToString(),version.ToString(),published,Sql.Utc(r,3)!,Sql.Optional(r,4)??"0","",""),
                    JsonSerializer.Deserialize<Dictionary<string,string?>>(r.GetString(2))!),actor.Org,version,p.Alias,data.Runtime.Budget.Graph+1);
            if(set.Count>data.Runtime.Budget.Graph) throw new InvalidOperationException("G1.Budget");
            foreach(var group in set.GroupBy(x=>x.Node.Table)) rows.Add(group.Key,group.ToList());
        }
        List<EvidenceNode> result=[];
        var seen=new HashSet<(string,string)>();
        Queue<Vertex> queue=new();
        void Add(Vertex v,string reason,string state)
        {
            if(!seen.Add((v.Node.Table,v.Node.Id))) return;
            result.Add(v.Node with {Basis=reason,Confidence=state});
            queue.Enqueue(v);
        }
        foreach(var item in rows.GetValueOrDefault(input.Table)??[])
            if(item.Node.Id==input.Key) Add(item,"来源主键","已核实关联");
        if(queue.Count==0) throw new InvalidOperationException("G1.Missing");
        while(queue.TryDequeue(out var v))
        {
            if (v.Node.Table=="Company" && input.Table!="Company") continue;
            foreach(var e in Edges.Where(x=>x.From==v.Node.Table || x.To==v.Node.Table))
            {
                bool forward=v.Node.Table==e.From;
                string target=forward?e.To:e.From;
                var key=v.Key(forward?e.Left:e.Right);
                string basis=$"{e.From}.{e.Left} = {e.To}.{e.Right}";
                var matches=(rows.GetValueOrDefault(target)??[]).Where(x=>key!=null && x.Key(forward?e.Right:e.Left)==key).ToList();
                if(matches.Count==0 && (forward || v.Node.Table=="t_activity_exchange_record" && target=="Winner"))
                    result.Add(v.Node with {Basis=basis,Confidence="关联缺失"});
                foreach(var match in matches)
                    Add(match,basis,e.Candidate ? matches.Count>1?"多候选":"业务规则待确认":
                        target.StartsWith("Stock")?"数据不可比":"已核实关联");
            }
        }
        foreach(var pair in versions)
        {
            Scope(db,"chain",pair.Key);
            Scope(db,"browse",pair.Key);
            if(db.Number("SELECT COUNT(*) FROM std_projection_applied WHERE projector_id=@p0 AND scope_version_id=@p1 AND visible=1",
                pair.Key,Guard.Id(pair.Value))!=1) throw new InvalidOperationException("G1.Stale");
        }
        return new(versions,result.Count,result.Skip((input.Page-1)*input.Size).Take(input.Size).ToList());
    }
}
