using System.Text.Json;
using HWJY.Collector.Core;
using HWJY.Collector.Local;

namespace HWJY.Data;

internal sealed record Observation(long Id, long ObjectId, long Version, long Origin, string Key, string Payload,
    string ObservedAt, string? SourceTime, string Change = "Observed")
{
    private readonly JsonElement raw = JsonSerializer.Deserialize<JsonElement>(Payload);
    public string? Field(string name) => raw.GetProperty("v").TryGetProperty(name, out var value) &&
        value.ValueKind != JsonValueKind.Null ? value.ToString() : null;
    public string SourceId => Field("id") ?? throw new InvalidDataException("G1.Key");
    public string[] Fields => raw.GetProperty("v").EnumerateObject().Select(f => f.Name).ToArray();
    public string? Type(string name) => raw.GetProperty("t").TryGetProperty(name, out var value) ? value.GetString() : null;
}

internal sealed record Publication(long Round, long Sequence, string Alias, Dictionary<string, string> Inputs, Dictionary<string, List<Observation>> Tables)
{
    public string? Contract {get;init;}
    public int ProfileVersion {get;init;}
    public List<Observation> Rows(string name) => Tables[name];
}

internal sealed class PublishedReader(LocalData data)
{
    private sealed record Version(long Id, long ObjectId, string Table, long Seq, long Base, long Previous, int Count, string Digest, int Page, string Snapshot);

    internal static void CheckChain(IReadOnlyList<(long Id,long Prev,long Seq)> chain,long first,long last,long? predecessor=null)
    {
        if (chain.Count == 0 || chain[0].Id != first || chain[0].Seq<1 ||
            (chain[0].Seq==1 ? chain[0].Prev!=0 : predecessor is not >0 || chain[0].Prev!=predecessor) || chain[^1].Id != last ||
            chain.Zip(chain.Skip(1)).Any(x => x.First.Id != x.Second.Prev || x.First.Seq + 1 != x.Second.Seq))
            throw new InvalidDataException("G1.Chain");
    }

    public Publication Restore(string alias, long round, string? frozen = null, bool work = false,Action<string,Observation[]>? consume=null)
    {
        var profile = data.Settings.Sources.Single(s => s.Alias == alias);
        using var db = data.Ods(work);
        // Identity comes from the authorised source. The publication defines its own field and object set.
        var saved = db.Read("""
            SELECT DISTINCT r.profile->>'$.contract', r.profile->>'$.ref'
            FROM int_run r JOIN int_source_object s ON s.id=r.source_object_id
            WHERE r.round_id=@p0 AND r.state='Published' AND s.source_instance_id=@p1 AND r.scope_key=@p2
            """, r => (Contract: Sql.Optional(r, 0), Hash: r.GetString(1)), round, profile.Instance, profile.Company.ToString());
        if (saved.Count != 1) throw new InvalidDataException("G1.Incomplete");
        var (contract, hash) = saved.Single();
        if (contract != null)
        {
            var original = JsonSerializer.Deserialize<SourceProfile>(contract)!;
            if (original.Instance != profile.Instance || original.Company != profile.Company ||
                original.Alias != alias || original.Database != profile.Database || original.Page is < 1 or > 500 ||
                original.Fingerprint != hash) throw new InvalidDataException("G1.Contract");
            profile = original;
        }
        else if (hash != profile.Fingerprint)
        {
            profile=data.Runtime.Legacy(profile,hash);
        }
        var versions = db.Read("""
            SELECT r.id,s.id,s.object_name,r.publish_seq,r.base_id,COALESCE(r.prev_id,0),r.row_count,r.content_digest,
                   r.profile->>'$.page',r.snapshot_id
            FROM int_run r JOIN int_source_object s ON r.source_object_id=s.id
            WHERE r.round_id=@p0 AND r.state='Published' AND s.source_instance_id=@p1 AND r.scope_key=@p2
              AND r.profile->>'$.ref'=@p3 ORDER BY s.id
            """, r => new Version(r.GetInt64(0), r.GetInt64(1), r.GetString(2), r.GetInt64(3), r.GetInt64(4), r.GetInt64(5),
            r.GetInt32(6), r.GetString(7), int.Parse(r.GetString(8)), r.GetString(9)), round, profile.Instance,
            profile.Company.ToString(), profile.Fingerprint);
        if (versions.Count != profile.Objects.Length || versions[0].Id != round || versions.Any(v => v.Page != profile.Page || v.Count<0 || v.Count>profile.Objects.Single(x=>x.Id==v.ObjectId).Limits.Rows) ||
            !versions.Select(v => (v.ObjectId, v.Table)).SequenceEqual(profile.Objects.Select(o => (o.Id, o.Name))) ||
            versions.Select(v => v.Snapshot).Distinct().Count() != 1) throw new InvalidDataException("G1.Incomplete");
        var inputs = versions.ToDictionary(v => v.Table, v => v.Id.ToString());
        if (frozen != null)
        {
            var expected = JsonSerializer.Deserialize<Dictionary<string, string>>(frozen)!;
            if (expected.Count != inputs.Count || inputs.Any(p => expected.GetValueOrDefault(p.Key) != p.Value))
                throw new InvalidDataException("G1.Mixed");
        }
        Dictionary<string, List<Observation>> tables = [];
        foreach (var v in versions)
        {
            var chain = db.Read("""
                SELECT id,COALESCE(prev_id,0),publish_seq FROM int_run
                WHERE source_object_id=@p0 AND scope_key=@p1 AND state='Published' AND base_id=@p2 AND publish_seq<=@p3
                ORDER BY publish_seq
                """, r => (Id: r.GetInt64(0), Prev: r.GetInt64(1), Seq: r.GetInt64(2)), v.ObjectId, profile.Company.ToString(), v.Base, v.Seq);
            var predecessor=db.Number("""
                SELECT id FROM int_run WHERE source_object_id=@p0 AND scope_key=@p1 AND state='Published' AND publish_seq=@p2
                """,v.ObjectId,profile.Company.ToString(),chain.FirstOrDefault().Seq-1);
            CheckChain(chain,v.Base,v.Id,predecessor);
            if(db.Number("""
                SELECT COUNT(*) FROM int_run h JOIN int_run r ON r.id=@p0 WHERE h.base_id=r.base_id
                 AND h.source_object_id=r.source_object_id AND h.scope_key=r.scope_key AND h.state='Published'
                 AND h.publish_seq<=r.publish_seq AND (h.schema_digest<>r.schema_digest OR h.content_digest IS NULL)
                """,v.Id)!=0) throw new InvalidDataException("G1.SchemaChain");
            // Only rows visible at the requested sequence. Missing is an observation, never a business deletion.
            var rows = db.Stream("""
                SELECT id,scope_version_id,source_key,typed_payload,observed_at,source_time,change_kind
                FROM (
                    SELECT id,scope_version_id,source_key,typed_payload,observed_at,source_time,change_kind,ROW_NUMBER() OVER(PARTITION BY source_key ORDER BY publish_seq DESC) pos
                    FROM v_nd_history h WHERE source_object_id=@p0 AND scope_key=@p1 AND publish_seq BETWEEN @p2 AND @p3
                ) latest WHERE pos=1 AND change_kind<>'AbsentObserved'
                ORDER BY CAST(SUBSTRING_INDEX(source_key,':',-1) AS SIGNED)
                """, r => new Observation(r.GetInt64(0), v.ObjectId, v.Id, r.GetInt64(1), r.GetString(2), r.GetString(3),
                    Sql.Utc(r, 4)!, Sql.Optional(r, 5),r.GetString(6)), v.ObjectId, profile.Company.ToString(), chain[0].Seq, v.Seq);
            List<Observation> materialized=[];
            List<string> hashes=[];
            var total=0;
            if(consume==null && v.Count>data.Runtime.Budget.Materialized) throw new InvalidDataException("G1.StreamRequired");
            foreach(var batch in rows.Chunk(v.Page))
            {
                total+=batch.Length;
                if (total>v.Count || hashes.Count>=16384) throw new InvalidDataException("G1.Budget");
                hashes.Add(Digests.Combine(batch.Select(r=>Digests.Hash(r.Payload))));
                if (consume==null) materialized.AddRange(batch);
                else consume(v.Table,batch);
            }
            if(total!=v.Count || Digests.Combine(hashes)!=v.Digest) throw new InvalidDataException("G1.Digest");
            tables.Add(v.Table,materialized);
        }
        return new(round, versions[0].Seq, alias, inputs, tables){Contract=hash,ProfileVersion=profile.ProfileVersion};
    }

    public Publication? Current(string alias, long? round = null)
    {
        using var main = data.Main();
        var entry = main.Read("""
          SELECT scope_version_id,inputs FROM std_projection_applied
          WHERE projector_id=@p0 AND visible=1 AND (@p1 IS NULL OR scope_version_id=@p1)
          ORDER BY publish_seq DESC,mapping_version DESC LIMIT 1
          """, r => (Round: r.GetInt64(0), Inputs: r.GetString(1)), alias, round).SingleOrDefault();
        if(entry.Round==0) return null;
        var result=Restore(alias,entry.Round,entry.Inputs);
        if(data.Managed(alias) && main.Number("""
            SELECT COUNT(*) FROM std_projection_applied WHERE projector_id=@p0
             AND scope_version_id=@p1 AND visible=1 AND subject_key='FULL'
            """,alias,entry.Round)!=1) return null;
        return result;
    }
}
