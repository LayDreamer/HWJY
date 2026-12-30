using System.Text.Json;
using HWJY.Collector.Core;
using HWJY.Data.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace HWJY.Data;

public partial class NandaService
{
    [HttpPost]
    public Task<PreviewResult> PreviewAsync([FromBody] RebuildInput input)=>Request((q,_)=>q.Preview(input));
    [HttpPost]
    public Task<string> RebuildAsync([FromBody] RebuildInput input)=>Request((q,_)=>q.Rebuild(input,Key()));
}

internal sealed partial class Queries
{
    private Publication Frozen(RebuildInput input,string action)
    {
        using var db=data.Main();
        var p=Scope(db,action,input.Source);
        if(p.Objects.Any(o=>o.Budget!=null) || !p.Objects.Any(o=>o.Name==input.Table && o.Budget==null)) throw new UnauthorizedAccessException();
        var round=Guard.Id(input.Round);
        return reader.Current(input.Source,round) ?? throw new InvalidOperationException("G1.Missing");
    }

    internal PreviewResult Preview(RebuildInput input)
    {
        var frozen=Frozen(input,"preview");
        using var db=data.Main();
        return CompareProjection(db,input,frozen,false);
    }

    internal string Rebuild(RebuildInput input,Guid request)
    {
        var frozen=Frozen(input,"rebuild");
        return Commit("rebuild",input.Source,input,request,(db,p)=>
        {
            if(input.Mapping==null || input.Preview==null || db.Number("""
                SELECT scope_version_id FROM std_projection_applied WHERE projector_id=@p0 AND visible=1
                 AND subject_key='FULL' ORDER BY publish_seq DESC LIMIT 1 FOR SHARE
                """,p.Alias)!=frozen.Round) throw new InvalidOperationException("G1.Stale");
            CompareProjection(db,input,frozen,true);
            return frozen.Round;
        });
    }

    private PreviewResult CompareProjection(Sql db,RebuildInput input,Publication pub,bool apply)
    {
        var p=Scope(db,apply?"rebuild":"preview",pub.Alias);
        var obj=p.Objects.Single(x=>x.Name==input.Table);
        if(db.Number("SELECT COUNT(*) FROM std_projection_applied WHERE scope_version_id=@p0 AND projector_id=@p1 AND visible=1",pub.Round,p.Alias)!=1)
            throw new InvalidOperationException("G1.Stale");
        var lo=Guard.OptionalId(input.First)??1;
        var hi=Guard.OptionalId(input.Last)??long.MaxValue;
        if(hi<lo) throw new ArgumentException();
        if(db.Number("SELECT COUNT(*) FROM mdm_nd_link WHERE org_id=@p0 AND object_id=@p1 AND valid_from IS NOT NULL",actor.Org,obj.Id)>data.Runtime.Budget.Materialized)
            throw new InvalidOperationException("G1.Budget");
        var links=db.Read("""
            SELECT row_id,e.revision,target_code FROM mdm_nd_link JOIN mdm_nd_effect e ON e.application=id WHERE org_id=@p0 AND object_id=@p1
             AND valid_from IS NOT NULL ORDER BY e.revision
            """,r=>(Key:r.GetInt64(0),Rev:r.GetInt64(1),Value:Sql.Optional(r,2)),actor.Org,obj.Id);
        var latest=links.Select(x=>x.Rev).DefaultIfEmpty().Max();
        long rev=input.Mapping=="0"?0:Guard.OptionalId(input.Mapping)??latest;
        if((rev!=0 && !links.Any(x=>x.Rev==rev)) || (apply && latest!=rev)) throw new InvalidOperationException("G1.Stale");
        var targets=links.Where(x=>x.Rev<=rev).GroupBy(x=>x.Key).ToDictionary(x=>x.Key,x=>x.Last().Value);
        if(db.Number("SELECT COUNT(*) FROM std_nd_rebuild WHERE org_id=@p0 AND object_id=@p1 AND row_id BETWEEN @p2 AND @p3",
            actor.Org,obj.Id,lo,hi)>data.Runtime.Budget.Materialized) throw new InvalidOperationException("G1.Budget");
        var prior=db.Read("""
            SELECT row_id,digest,target_code,scope_version_id,mapping_version FROM std_nd_rebuild
             WHERE org_id=@p0 AND object_id=@p1 AND row_id BETWEEN @p2 AND @p3 ORDER BY row_id
            """,r=>(Id:r.GetInt64(0),Hash:r.GetString(1),Target:Sql.Optional(r,2),Round:r.GetInt64(3),Rev:r.GetInt64(4)),
            actor.Org,obj.Id,lo,hi).ToDictionary(x=>x.Id);
        var notes=SandboxProjection.Inspect(pub).ToDictionary(x=>x.Row.Id,x=>x.Details);
        List<string> changes=[],proof=[];
        List<(long Key,string? Target,string Json,string Hash)> writes=[];
        int added=0,changed=0,same=0;
        foreach(var row in pub.Rows(obj.Name))
        {
            long key=long.Parse(row.SourceId);
            if(key<lo || key>hi) continue;
            var target=targets.GetValueOrDefault(key);
            var fields=SandboxProjection.Fields(pub,obj.Name,row,notes);
            var json=JsonSerializer.Serialize(new {fields,note=notes.GetValueOrDefault(row.Id,""),target});
            var digest=Digests.Hash(json);
            bool present=prior.Remove(key,out var old);
            proof.Add($"{key}/{old.Hash}/{digest}");
            if(!present) { added++; changes.Add($"{key} 新增 {target}"); }
            else if(old.Hash!=digest) { changed++; changes.Add($"{key} 变更 {old.Target??"未映射"} → {target??"未映射"}"); }
            else same++;
            if(!present || old.Hash!=digest || old.Round!=pub.Round || old.Rev!=rev) writes.Add((key,target,json,digest));
        }
        foreach(var old in prior.Values)
        {
            proof.Add($"{old.Id}/{old.Hash}/-");
            changes.Add($"{old.Id} 失效 {old.Target}");
        }
        var stamp=Digests.Hash(JsonSerializer.Serialize(new {obj.Id,pub.Round,lo,hi,rev,proof}));
        if(apply)
        {
            if(input.Preview!=stamp) throw new InvalidOperationException("G1.Stale");
            foreach(var old in prior.Values)
                db.Write("DELETE FROM std_nd_rebuild WHERE org_id=@p0 AND object_id=@p1 AND row_id=@p2",actor.Org,obj.Id,old.Id);
            foreach(var w in writes)
                db.Write("""
                    INSERT INTO std_nd_rebuild(org_id,object_id,row_id,scope_version_id,mapping_version,target_code,payload,digest)
                    VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7)
                    ON DUPLICATE KEY UPDATE scope_version_id=@p3,mapping_version=@p4,target_code=@p5,payload=@p6,digest=@p7
                    """,actor.Org,obj.Id,w.Key,pub.Round,rev,w.Target,w.Json,w.Hash);
        }
        return new(rev.ToString(),stamp,added,changed,prior.Count,same,changes.Take(30).ToList());
    }
}
