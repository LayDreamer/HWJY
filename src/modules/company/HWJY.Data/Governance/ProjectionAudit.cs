using System.Text.Json;
using HWJY.Collector.Core;

namespace HWJY.Data;

// Compare the immutable edition. mdm_nd_link, issue disposition and std_nd_rebuild
// are separate operator revisions and must not silently replace the published input.
internal static class ProjectionAudit
{
    internal record Row(long Id,long Observation,long Version,string Kind,string At,string Note,
        string? Reason,string? Details,Dictionary<string,string?> Fields);

    internal static string Fingerprint(Row row) => Digests.Hash(JsonSerializer.Serialize(new {
        row.Id,row.Observation,row.Version,row.Kind,row.At,row.Note,row.Reason,row.Details,
        Fields=row.Fields.OrderBy(x=>x.Key,StringComparer.Ordinal).ToArray()
    }));

    internal static void Verify(LocalData data,string alias,long round,Action pulse)
    {
        var org=data.Settings.Org;
        var profile=data.Settings.Sources.Single(p=>p.Alias==alias);
        using var db=data.Main();
        var applied=db.Read("""
            SELECT inputs,projector_version,mapping_version FROM std_projection_applied
            WHERE projector_id=@p0 AND scope_version_id=@p1 AND subject_key='FULL' AND visible=1
            """,r=>(Inputs:r.GetString(0),Version:r.GetInt64(1),Mapping:r.GetInt64(2)),alias,round).Single();
        using var spool=Projector.Spool(profile,data.Runtime.Budget.SpoolBytes);
        var pub=new PublishedReader(data).Restore(alias,round,applied.Inputs,false,spool==null?null:spool.Append);
        spool?.Attach(pub);
        var digest=Digests.Hash(JsonSerializer.Serialize(new {org,profile.Instance,profile.Company,
            alias,round,pub.Contract,pub.ProfileVersion,applied.Version,applied.Mapping}));
        int total=0, issues=0;
        var cursor=new Dictionary<long,long>();
        void CompareBlock(Publication block,string? only)
        {
            var findings=SandboxProjection.Inspect(block).ToDictionary(x=>x.Row.Id);
            var notes=findings.ToDictionary(x=>x.Key,x=>x.Value.Details);
            foreach(var (name,rows) in block.Tables.OrderBy(x=>x.Key,StringComparer.Ordinal))
            {
                if(only!=null && name!=only) continue;
                foreach(var page in rows.Chunk(200))
                {
                    pulse();
                    var oid=page[0].ObjectId;
                    var actual=db.Read("""
                        SELECT f.row_id,f.observation_id,f.input_id,f.change_kind,f.observed_at,f.review_note,
                               q.reason_code,q.details,f.fields_json
                        FROM v_nd_fact f LEFT JOIN dq_issue q ON q.detected_scope_version_id=f.input_id
                         AND q.source_object_id=f.object_id AND q.observation_id=f.observation_id
                        WHERE f.org_id=@p0 AND f.scope_version_id=@p1 AND f.object_id=@p2 AND f.row_id>@p3
                        ORDER BY f.row_id LIMIT @p4
                        """,r=>new Row(r.GetInt64(0),r.GetInt64(1),r.GetInt64(2),r.GetString(3),Sql.Utc(r,4)!,
                        r.GetString(5),Sql.Optional(r,6),Sql.Optional(r,7),
                        JsonSerializer.Deserialize<Dictionary<string,string?>>(r.GetString(8))!),
                        org,round,oid,cursor.GetValueOrDefault(oid),page.Length);
                    for(int i=0;i<page.Length;i++)
                    {
                        var row=page[i];
                        var finding=findings.GetValueOrDefault(row.Id);
                        var expected=new Row(long.Parse(row.SourceId),row.Id,row.Version,SandboxProjection.Change(row),
                            row.ObservedAt,finding?.Details??"",finding?.Reason,finding?.Details,
                            SandboxProjection.Fields(block,name,row,notes));
                        if(finding!=null) issues++;
                        var hash=Fingerprint(expected);
                        if(i>=actual.Count || hash!=Fingerprint(actual[i]))
                        {
                            Console.Error.WriteLine($"Replay mismatch round={round} object={oid} offset={total} expected={hash[..16]}");
                            throw new InvalidDataException("G1.Replay");
                        }
                        digest=Digests.Hash($"{digest}/{oid}/{hash}");
                        cursor[oid]=expected.Id;
                        total++;
                    }
                }
            }
        }
        CompareBlock(pub,null);
        if(spool!=null) foreach(var block in spool.Blocks(pub)) CompareBlock(block,spool.Child);
        pulse();
        var counts=db.Read("""
            SELECT COUNT(*),COALESCE(SUM(review_note<>''),0) FROM v_nd_fact
            WHERE org_id=@p0 AND scope_version_id=@p1
            """,r=>(Rows:r.GetInt64(0),Notes:r.GetInt64(1)),org,round).Single();
        var recorded=db.Number("""
            SELECT COUNT(*) FROM std_nd_slice s JOIN dq_issue q ON q.detected_scope_version_id=s.input_id
            WHERE s.org_id=@p0 AND s.scope_version_id=@p1
            """,org,round);
        if(counts.Rows!=total || counts.Notes!=issues || recorded!=issues)
        {
            Console.Error.WriteLine($"Replay mismatch round={round} rows={counts.Rows}/{total} notes={counts.Notes} issues={recorded}/{issues}");
            throw new InvalidDataException("G1.Replay");
        }
        Console.WriteLine($"Replay round={round} rows={total} digest={digest}");
    }
}
