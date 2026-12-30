using System.Text.Json;
using HWJY.Collector.Core;
using HWJY.Data.Contracts;

namespace HWJY.Data;

// Persist only approved fields and masked outbound DTOs. One index per published round, independent of mapping changes.
internal static class SampleIndex
{
    internal static void Save(Sql db, long org, Publication pub, Relationships? graph)
    {
        if (db.Number("SELECT EXISTS(SELECT 1 FROM std_nd_fact WHERE org_id=@p0 AND scope_version_id=@p1)",org,pub.Round)!=0) return;
        void Insert(IEnumerable<object> records)
        {
            foreach(var chunk in records.Chunk(80))
                db.Write("""
                    INSERT INTO std_nd_fact(org_id,scope_version_id,object_id,row_id,observation_id,input_id,change_kind,fields_json,review_note,observed_at)
                    SELECT @p0,@p1,j.oid,j.rid,j.obs,j.ver,'Sample',j.fields,'',j.at_utc FROM JSON_TABLE(@p2,'$[*]' COLUMNS(
                      oid BIGINT PATH '$.oid',rid BIGINT PATH '$.id',obs BIGINT PATH '$.obs',ver BIGINT PATH '$.ver',
                      fields JSON PATH '$.fields',at_utc DATETIME(6) PATH '$.at')) j
                    """,org,pub.Round,JsonSerializer.Serialize(chunk));
        }
        var products=pub.Rows("Product");
        var flags=Quality.Labels(products);
        Insert(products.Select(r=>new {oid=r.ObjectId,id=r.SourceId,obs=r.Id,ver=r.Version,
            fields=new {r.Key,r.Origin, v=JsonSerializer.Deserialize<JsonElement>(r.Payload).GetProperty("v"), flags=flags[r.Id]},at=r.ObservedAt}));
        if (graph==null) return;
        var lines=pub.Rows("SheetDetail").ToDictionary(x=>x.SourceId);
        Insert(graph.Lines.Select((x,i)=>{
            var r=lines[x.Line.Line];
            return new {oid=r.ObjectId,id=i+1,obs=r.Id,ver=r.Version,fields=new {x.Line,x.ProductKey,
                hashes=x.Codes.Select(Digests.Hash)},at=r.ObservedAt};
        }));
    }
}

internal sealed partial class Queries
{
    private (long Round,long Sequence)? Indexed(Sql db,string source,long? round)
    {
        if (!data.Extended) return null;
        var found=db.Read("""
            SELECT scope_version_id,publish_seq FROM std_projection_applied WHERE projector_id=@p0 AND visible=1
              AND (@p1 IS NULL OR scope_version_id=@p1) ORDER BY publish_seq DESC,mapping_version DESC LIMIT 1
            """,r=>(Round:r.GetInt64(0),Sequence:r.GetInt64(1)),source,round).SingleOrDefault();
        return found.Round!=0 && db.Number("SELECT EXISTS(SELECT 1 FROM std_nd_fact WHERE org_id=@p0 AND scope_version_id=@p1 AND object_id=@p2)",
            actor.Org,found.Round,ObjectId(source))==1 ? found : null;
    }

    private Page<ProductRow> IndexedProducts(Sql db,string source,long round,long? asOf,string? keyword,string? category,bool? mapped,int page,int size)
    {
        var links=Mappings(db,source,asOfRound:asOf).Where(x=>asOf!=null||x.Until==null).ToDictionary(x=>x.SourceKey);
        var missing=data.Settings.UnsampledProductFields.GetValueOrDefault(source)??[];
        const string where="""
            FROM std_nd_fact WHERE org_id=@p0 AND scope_version_id=@p1 AND object_id=@p2
            AND (@p3 IS NULL OR LOCATE(BINARY @p3,BINARY fields_json->>'$.v.name')>0 OR LOCATE(BINARY @p3,BINARY fields_json->>'$.v.pcode')>0 OR CAST(row_id AS CHAR)=@p3)
            AND (@p4 IS NULL OR fields_json->>'$.v.catgory_id'=@p4)
            AND (@p5 IS NULL OR JSON_CONTAINS(@p6,fields_json->'$.Key')=@p5)
            """;
        object?[] args=[actor.Org,round,ObjectId(source),string.IsNullOrEmpty(keyword)?null:keyword,string.IsNullOrEmpty(category)?null:category,mapped,JsonSerializer.Serialize(links.Keys)];
        var count=db.Number("SELECT COUNT(*) "+where,args);
        var result=db.Read("SELECT row_id,fields_json,input_id,observation_id,observed_at "+where+" ORDER BY row_id LIMIT @p7 OFFSET @p8",r=>{
            using var json=JsonDocument.Parse(r.GetString(1));
            var item=json.RootElement;
            var v=item.GetProperty("v");
            string? Field(string k)=>v.TryGetProperty(k,out var value)&&value.ValueKind!=JsonValueKind.Null?value.ToString():null;
            var key=item.GetProperty("Key").GetString()!;
            var target=links.GetValueOrDefault(key)?.UnifiedId;
            var flags=item.GetProperty("flags").Deserialize<List<string>>()!;
            if(target==null) flags.Add("未确认映射");
            return new ProductRow(source,Instance(source),ObjectId(source).ToString(),r.GetInt64(0).ToString(),key,r.GetInt64(2).ToString(),
                item.GetProperty("Origin").ToString(),r.GetInt64(3).ToString(),Field("company_id")!,Field("pcode"),Field("name"),Field("catgory_id"),
                Field("spec"),Field("pack_level"),Field("pack_rate"),Field("pure"),Field("delete"),Field("is_checked"),Field("time"),
                Sql.Utc(r,4)!,target,flags.ToArray(),missing.Except(v.EnumerateObject().Select(x=>x.Name)).ToArray());
        },[..args,size,(page-1)*size]);
        return new((int)count,result);
    }

    internal TracePage IndexedTrace(Sql db,long round,long seq,TraceFilter input,string? unified=null)
    {
        var historical=Guard.OptionalId(input.Round);
        var links=Mappings(db,"activity",unified,historical).Where(m=>historical!=null||m.Until==null).ToDictionary(m=>m.SourceKey);
        const string where="""
            FROM std_nd_fact WHERE org_id=@p0 AND scope_version_id=@p1 AND object_id=206
            AND (@p2='' OR fields_json->>'$.Line.Activity'=@p2)
            AND (@p3='' OR fields_json->>'$.Line.Sheet'=@p3)
            AND (@p4='' OR fields_json->>'$.Line.Product'=@p4 OR LOCATE(BINARY @p4,BINARY fields_json->>'$.Line.ProductName')>0)
            AND (@p5='' OR JSON_CONTAINS(fields_json,JSON_QUOTE(@p5),'$.hashes'))
            AND (@p6 IS NULL OR JSON_CONTAINS(@p6,fields_json->'$.ProductKey'))
            """;
        object?[] args=[actor.Org,round,input.Activity??"",input.Sheet??"",input.Product??"",
            string.IsNullOrEmpty(input.Code)?"":Digests.Hash(input.Code),unified==null?null:JsonSerializer.Serialize(links.Keys)];
        var stats=db.Read("WITH matched AS (SELECT fields_json->'$.Line' l "+where+"""
            ), units AS (SELECT u.* FROM matched m JOIN JSON_TABLE(CAST(m.l AS JSON),'$.Units[*]' COLUMNS(
              uid BIGINT PATH '$.Id',slot_code VARCHAR(64) PATH '$.Slot',
              NESTED PATH '$.Scans[*]' COLUMNS(sid BIGINT PATH '$.Id'),
              NESTED PATH '$.Winners[*]' COLUMNS(wid BIGINT PATH '$.Id',ok INT PATH '$.Eligible'))) u ON TRUE)
            SELECT COUNT(*),COUNT(DISTINCT l->>'$.Company'),COUNT(DISTINCT l->>'$.Sheet'),COUNT(DISTINCT l->>'$.Line'),
              COUNT(DISTINCT l->>'$.Link'),(SELECT COALESCE(SUM(qty),0) FROM (SELECT MAX(CAST(l->>'$.Quantity' AS SIGNED)) qty FROM matched GROUP BY l->>'$.Line') totals),
              COUNT(DISTINCT l->>'$.Box'),(SELECT COUNT(DISTINCT uid) FROM units),(SELECT COUNT(DISTINCT uid,slot_code) FROM units),
              (SELECT COUNT(DISTINCT sid) FROM units),(SELECT COUNT(DISTINCT wid) FROM units WHERE ok=1),
              (SELECT COUNT(*) FROM (SELECT uid FROM units GROUP BY uid HAVING COUNT(sid)>0 AND MAX(ok)=1) both_hits) FROM matched
            """,r=>(Total:r.GetInt32(0),Summary:new TraceSummary(r.GetInt32(1),r.GetInt32(2),r.GetInt32(3),r.GetInt32(4),r.GetInt32(5),
                r.GetInt32(6),r.GetInt32(7),r.GetInt32(8),r.GetInt32(9),r.GetInt32(10),r.GetInt32(11))),args).Single();
        var items=db.Read("SELECT fields_json->'$.Line',fields_json->>'$.ProductKey' "+where+" ORDER BY row_id LIMIT @p7 OFFSET @p8",
            r=>JsonSerializer.Deserialize<Outbound>(r.GetString(0))! with {UnifiedId=links.GetValueOrDefault(r.GetString(1))?.UnifiedId},
            [..args,input.Size,(input.Page-1)*input.Size]);
        var alerts=db.Read("SELECT result_ref FROM std_projection_applied WHERE projector_id='activity' AND publish_seq>@p0 AND result_ref='Quarantined' LIMIT 1",
            _=>"新一轮关联异常，当前保留上次完整结果",seq);
        return new(stats.Total,items,stats.Summary,alerts.ToArray());
    }
}
