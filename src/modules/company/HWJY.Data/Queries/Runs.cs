using HWJY.Data.Contracts;

namespace HWJY.Data;

internal sealed partial class Queries
{
    private List<RunInfo> ReadRuns(Sql ods, string source, long? id, int page=1, int size=1,int minimum=0)
    {
        return ods.Read("""
            SELECT r.id,r.round_id,s.source_instance_id,r.scope_key,s.object_name,r.schedule_key,r.state,r.attempt_no,
                r.started_at,r.ended_at,r.row_count,COALESCE(b.qty,0),r.added,r.changed,r.absent,COALESCE(b.batches,0),
                COALESCE((SELECT state FROM int_projection_work w WHERE w.scope_version_id=r.round_id ORDER BY mapping_version DESC LIMIT 1),'—'),
                r.error_code,r.publish_seq,r.base_id,r.prev_id,c.scope_version_id,r.content_digest,r.profile_ver,
                r.schema_digest,r.published_at,TIMESTAMPDIFF(MICROSECOND,r.started_at,COALESCE(r.ended_at,UTC_TIMESTAMP(6)))
            FROM int_run r JOIN int_source_object s ON r.source_object_id=s.id
            JOIN int_checkpoint c ON c.source_object_id=s.id AND c.scope_key=r.scope_key
            LEFT JOIN (SELECT run_id,attempt_no,SUM(row_count) qty,COUNT(*) batches FROM ods_batch GROUP BY run_id,attempt_no) b
            ON b.run_id=r.id AND b.attempt_no=r.attempt_no
            WHERE s.source_instance_id=@p0 AND r.profile_ver>=@p4 AND (@p1 IS NULL OR r.id=@p1) ORDER BY r.id DESC LIMIT @p2 OFFSET @p3
            """, r => new RunInfo(r.GetInt64(0).ToString(), r.GetInt64(1).ToString(), r.GetString(2), r.GetString(3), r.GetString(4),
                r.GetString(5), r.GetString(6), r.GetInt32(7), Sql.Utc(r, 8), Sql.Utc(r, 9), r.IsDBNull(10) ? r.GetInt32(11) : r.GetInt32(10),
                r.GetInt32(11), r.IsDBNull(10) ? 0 : r.GetInt32(10), r.IsDBNull(12) ? 0 : r.GetInt32(12), r.IsDBNull(13) ? 0 : r.GetInt32(13),
                r.IsDBNull(14) ? 0 : r.GetInt32(14), r.GetInt32(15), r.GetString(16), Sql.Optional(r, 17), Sql.Optional(r, 18), Sql.Optional(r, 19),
                Sql.Optional(r, 20), Sql.Optional(r, 21), Sql.Optional(r, 22), r.GetInt32(23), r.GetString(24), Sql.Utc(r, 25),
                r.IsDBNull(26) ? null : r.GetInt64(26) / 1000000d), Instance(source), id, size, (page-1)*size,minimum);
    }
    public Page<RunInfo> Runs(string source, int page, int size)
    {
        using var main = Authorized("runs", source);
        using var ods = data.Ods();
        return RunPage(ods,source,page,size);
    }
    internal Page<RunInfo> RunPage(Sql ods,string source,int page,int size,int minimum=0)
    {
        Guard.Page(page,size);
        var total=ods.Number("SELECT COUNT(*) FROM int_run r JOIN int_source_object s ON r.source_object_id=s.id WHERE s.source_instance_id=@p0 AND r.profile_ver>=@p1",Instance(source),minimum);
        return new((int)total, ReadRuns(ods,source,null,page,size,minimum));
    }
    public RunDetails Run(string source, string id)
    {
        using var main = Authorized("run", source);
        using var ods = data.Ods();
        var info = ReadRuns(ods, source, Guard.Id(id)).SingleOrDefault() ?? throw new InvalidOperationException("G1.Missing");
        var batches = ods.Read("""
            SELECT attempt_no,batch_seq,row_count,content_digest,state,staged_at
            FROM ods_batch WHERE run_id=@p0 ORDER BY attempt_no,batch_seq
            """, r => new BatchInfo(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetString(3), r.GetString(4), Sql.Utc(r, 5)!), info.Id);
        var inputs = info.State == "Published" ? reader.Restore(source, Guard.Id(info.Round)).Inputs : [];
        return new(info, batches, inputs, (int)main.Number("SELECT COUNT(*) FROM dq_issue WHERE detected_scope_version_id=@p0 AND " + IssueScope.Predicate(data, actor, source), info.Id));
    }

    private List<Issue> FindIssues(Sql main, string source, long? id, long? version = null, long? observation = null,int page=1,int size=100)
    {
        var profile = data.Settings.Sources.Single(p => p.Alias == source);
        var objects = profile.Objects.Select(x => x.Id).ToArray();
        var issues = main.Read("""
            SELECT id,source_object_id,reason_code,details,state,detected_scope_version_id,observation_id,
                   handled_by,reviewer_id,evidence_ref,review_ref FROM dq_issue
            WHERE (@p0 IS NULL OR id=@p0) AND (@p1 IS NULL OR detected_scope_version_id=@p1)
              AND (@p2 IS NULL OR observation_id=@p2)
            """ + $" AND {IssueScope.Predicate(data, actor, source)} ORDER BY id DESC LIMIT @p3 OFFSET @p4",
            r => new Issue(r.GetInt64(0).ToString(), source, r.GetInt64(1).ToString(), null, r.GetString(2), r.GetString(3), r.GetString(4),
                r.GetInt64(5).ToString(), Sql.Optional(r, 6), null, Sql.Optional(r, 7), Sql.Optional(r, 8), Sql.Optional(r, 9), Sql.Optional(r, 10)),
                id, version, observation,size,(page-1)*size);
        if (issues.Count == 0) return [];
        using var ods = data.Ods();
        var lookup = ods.Read($"""
            SELECT id,source_key,scope_version_id FROM v_nd_history
            WHERE source_object_id IN ({string.Join(',', objects)}) AND id IN ({string.Join(',', issues.Select(i => Guard.OptionalId(i.Observation) ?? 0))})
            """, r => (Id: r.GetInt64(0).ToString(), Key: r.GetString(1), Origin: r.GetInt64(2).ToString())).ToDictionary(x => x.Id);
        return issues.Select(i => lookup.TryGetValue(i.Observation ?? "", out var item) ? i with { SourceKey = item.Key, Origin = item.Origin } : i).ToList();
    }
    public Page<Issue> Issues(string source, string? version, int page, int size)
    {
        using var main = Authorized("issues", source);
        Guard.Page(page,size);
        var v=Guard.OptionalId(version);
        var total=main.Number("SELECT COUNT(*) FROM dq_issue WHERE (@p0 IS NULL OR detected_scope_version_id=@p0) AND "+IssueScope.Predicate(data,actor,source),v);
        return new((int)total,FindIssues(main, source, null, v,null,page,size));
    }
    public Issue Issue(string source, string id)
    {
        using var main = Authorized("issue", source);
        return FindIssues(main, source, Guard.Id(id)).SingleOrDefault() ?? throw new InvalidOperationException("G1.Missing");
    }
    public List<FieldValue> Raw(string source, string version, string observation)
    {
        using var main = Authorized("raw", source);
        using var ods = data.Ods();
        var round = ods.Number("""
            SELECT round_id FROM int_run r JOIN int_source_object s ON s.id=r.source_object_id
            WHERE r.id=@p0 AND r.state='Published' AND s.source_instance_id=@p1
            """, Guard.Id(version), Instance(source));
        if (round == 0) throw new InvalidOperationException("G1.Missing");
        var row = reader.Restore(source, round).Tables.Values.SelectMany(x => x)
            .SingleOrDefault(r => r.Version.ToString() == version && r.Id.ToString() == observation) ?? throw new InvalidOperationException("G1.Missing");
        return row.Fields.Select(name =>
        {
            string? value = row.Field(name);
            if (name is "code" or "acode") return new FieldValue(name, row.Type(name), null, "受保护");
            return new FieldValue(name, row.Type(name), value, value == null ? "SQL NULL" : value == "" ? "空字符串" : "原值");
        }).ToList();
    }
}
