using System.Data;
using System.Data.Common;
using System.Globalization;
using FreeSql;
using HWJY.Marketing.Contracts;

namespace HWJY.Marketing.CodeTrace;

/// <summary>All state, immutable events and retry pointers share one main DB transaction.</summary>
public sealed class CaseStore(IFreeSql db)
{
    private const string IdentityColumns =
        "c.id,c.code_id,c.physical_item_id,c.source_instance,c.original_status,c.reason,c.occurred_at";
    private const string EntryColumns = """
        e.version_no,e.action,e.at_utc,e.evidence_ref,e.decision,e.conclusion,e.state,e.appeal_id,
        e.mapping_version,e.product_id,e.relation_version,e.mapping_status,e.recheck_status,e.correction_status,e.receipt_id
        """;

    private static TraceFault Stale() => new("CT.Stale", "原单版本已变化，请刷新核对");
    private static TraceFault Denied() => new("CT.Scope", "当前无权访问此工单");

    private T WithTransaction<T>(Actor actor, Func<Session, T> run, bool write = false)
    {
        if (actor.UserId <= 0 || string.IsNullOrWhiteSpace(actor.SubjectId) || string.IsNullOrWhiteSpace(actor.OrgId))
            throw Denied();
        using var unit = db.CreateUnitOfWork();
        unit.IsolationLevel = write ? IsolationLevel.ReadCommitted : IsolationLevel.RepeatableRead;
        var transaction = unit.GetOrBeginTransaction();
        try
        {
            var result = run(new Session(transaction, actor));
            unit.Commit();
            return result;
        }
        catch { unit.Rollback(); throw; }
    }

    public bool IsAdopted(Actor actor, string codeId) => !string.IsNullOrEmpty(codeId) && WithTransaction(actor, s =>
        s.Scalar("""
            SELECT COUNT(*) FROM mkt_ct_case c WHERE c.subject_id=@subject AND c.org_id=@org
             AND c.code_id=@p0 AND c.adopted=1
            """, codeId) != 0);

    public bool IsHeld(Actor actor, string physicalItemId, string codeId) =>
        (!string.IsNullOrEmpty(physicalItemId) || !string.IsNullOrEmpty(codeId)) && WithTransaction(actor, s =>
            s.Scalar("""
                SELECT COUNT(*) FROM mkt_ct_case c WHERE c.subject_id=@subject AND c.org_id=@org
                 AND c.business_key=@p0 AND c.held=1
                """, CaseFlow.BusinessKey(physicalItemId, codeId)) != 0);

    public CasePage List(Actor actor, CaseFilter filter)
    {
        if (filter.ExpectedOrgId != actor.OrgId) throw Denied();
        if (filter.Page is < 1 or > 100000 || filter.Size is < 1 or > 100)
            throw new TraceFault("CT.Page", "页码或每页数量无效，每页最多 100 条");
        if (!string.IsNullOrEmpty(filter.State) && !CaseFlow.States.Contains(filter.State))
            throw new TraceFault("CT.State", "请核对工单状态");
        if (filter.CodeId?.Length > 128 || filter.CodeId?.Any(char.IsControl) == true)
            throw new TraceFault("CT.Input", "请核对码标识");
        var id = string.IsNullOrEmpty(filter.CaseId) ? 0 : CaseFlow.Number(filter.CaseId, "工单编号");
        const string where = """
            WHERE c.subject_id=@subject AND c.org_id=@org AND (@p0='' OR c.state=@p0)
              AND (@p1='' OR c.code_id=@p1) AND (@p2=0 OR c.id=@p2)
            """;
        return WithTransaction(actor, s =>
        {
            var count = s.Scalar("SELECT COUNT(*) FROM mkt_ct_case c " + where, filter.State ?? "", filter.CodeId ?? "", id);
            var items = s.Read($"""
                SELECT {IdentityColumns},{EntryColumns},
                  NOT EXISTS(SELECT 1 FROM mkt_ct_event h WHERE h.case_id=c.id AND h.appeal_id=e.appeal_id
                       AND h.actor_id=@user AND h.action IN ('open','supplement','submit','appeal'))
                FROM mkt_ct_case c JOIN mkt_ct_event e ON e.case_id=c.id AND e.version_no=c.version_no
                {where}
                ORDER BY c.updated_at DESC,c.id DESC LIMIT @p3 OFFSET @p4
                """, r => CaseFlow.Row(Identity(r), Entry(r, 7), r.GetBoolean(22)), filter.State ?? "",
                filter.CodeId ?? "", id, filter.Size, (filter.Page - 1) * filter.Size);
            return new CasePage(checked((int)count), items);
        });
    }

    public CaseDetail Detail(Actor actor, string caseId) => WithTransaction(actor, s =>
        ReadDetail(s, CaseFlow.Number(caseId, "工单编号")));

    public CaseDetail Execute(Actor actor, CaseCommand input, Guid key, TraceResult? probe,
        Func<string, DateTimeOffset, TraceResult> adopted, Action<DbTransaction> guard)
    {
        if (input.ExpectedOrgId != actor.OrgId) throw Denied();
        if (key == Guid.Empty) throw new TraceFault("CT.Key", "请求标识无效");
        CaseFlow.Validate(input);
        var request = key.ToString("D");
        var digest = CaseFlow.Hash(new { actor.SubjectId, actor.OrgId, actor.UserId, Input = input });
        return WithTransaction(actor, s =>
        {
            guard(s.Transaction);
            // Lock order: permission, caller/key, item, then immutable append. Lost HTTP responses
            // and concurrent retransmissions both resolve to the same committed event prefix.
            s.Write("""
                INSERT INTO mkt_ct_receipt(actor_id,request_key,subject_id,org_id,action,digest,created_at)
                VALUES(@user,@p0,@subject,@org,@p1,@p2,UTC_TIMESTAMP(6)) ON DUPLICATE KEY UPDATE request_key=request_key
                """, request, input.Action, digest);
            var previous = s.Read("""
                SELECT digest,COALESCE(case_id,0),COALESCE(version_no,0)
                FROM mkt_ct_receipt WHERE actor_id=@user AND request_key=@p0 FOR UPDATE
                """, r => (Digest: r.GetString(0), Id: r.GetInt64(1), Version: r.GetInt64(2)), request).Single();
            if (previous.Digest != digest)
                throw new TraceFault("CT.Conflict", "同一请求标识已绑定不同的办理内容");
            if (previous.Id > 0) return ReadDetail(s, previous.Id, previous.Version);

            var id = input.Action == "open" ? EnsureOpen(s, probe) : CaseFlow.Number(input.CaseId, "工单编号");
            var (identity, version) = Head(s, id, true);
            var history = History(s, id, version);
            long target = version;
            if (version == 0 || input.Action != "open")
            {
                var now = s.Read("SELECT UTC_TIMESTAMP(6)", r => Utc(r, 0)).Single();
                var entry = version == 0
                    ? CaseFlow.Open(probe ?? throw Stale(), now)
                    : CaseFlow.Next(identity, history, actor.UserId, input, now, adopted);
                target = CaseFlow.Number(entry.Version, "工单版本");
                if (target == version + 1)
                {
                    Append(s, id, entry, now, version);
                    history.Add(new CaseStep(actor.UserId, entry));
                }
                else if (target <= version) history = history.Take(checked((int)target)).ToList();
                else throw Stale();
            }
            if (s.Write("""
                UPDATE mkt_ct_receipt SET case_id=@p1,version_no=@p2
                WHERE actor_id=@user AND request_key=@p0 AND subject_id=@subject AND org_id=@org AND case_id IS NULL
                """, request, id, target) != 1) throw Stale();
            return CaseFlow.Detail(identity, history, actor.UserId);
        }, write: true);
    }

    private static long EnsureOpen(Session s, TraceResult? probe)
    {
        if (probe == null || string.IsNullOrWhiteSpace(probe.Status) || probe.Status == "Identified" ||
            !DateTimeOffset.TryParse(probe.OccurredAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var occurred) ||
            occurred.UtcDateTime.Year < 1000)
            throw new TraceFault("CT.Probe", "识别凭据失效或没有待核异常，请重新识别");
        var item = CaseFlow.BusinessKey(probe.PhysicalItemId, probe.CodeId, probe.SourceKey);
        s.Write("""
            INSERT INTO mkt_ct_case(subject_id,org_id,business_key,code_id,physical_item_id,source_instance,
              original_status,reason,occurred_at,version_no,state,updated_at)
            VALUES(@subject,@org,@p0,@p1,@p2,@p3,@p4,@p5,@p6,0,'PendingEvidence',UTC_TIMESTAMP(6))
            ON DUPLICATE KEY UPDATE business_key=business_key
            """, item, probe.CodeId, probe.PhysicalItemId, probe.SourceInstance, probe.Status, probe.Reason, occurred.UtcDateTime);
        return s.Scalar("""
            SELECT id FROM mkt_ct_case WHERE subject_id=@subject AND org_id=@org AND business_key=@p0 FOR UPDATE
            """, item);
    }

    private static void Append(Session s, long id, CaseEntry e, DateTimeOffset now, long version)
    {
        if (s.Write("""
            INSERT INTO mkt_ct_event(case_id,version_no,actor_id,action,receipt_id,at_utc,evidence_ref,decision,
                 conclusion,state,appeal_id,mapping_version,product_id,relation_version,mapping_status,recheck_status,correction_status)
            VALUES(@p0,@p1,@user,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11,@p12,@p13,@p14,@p15)
            """, id, version + 1, e.Action, e.ReceiptId, now.UtcDateTime, e.EvidenceRef, e.Decision, e.Conclusion, e.State,
            e.AppealId, e.MappingVersion, e.ProductId, e.RelationVersion, e.MappingStatus, e.RecheckStatus, e.CorrectionStatus) != 1)
            throw Stale();
        var held = e.State != "Closed" || e.Conclusion != "Propose" || e.RecheckStatus != "Passed";
        if (s.Write("""
            UPDATE mkt_ct_case SET version_no=version_no+1,state=@p0,updated_at=@p1,adopted=adopted OR @p2,held=@p3
            WHERE id=@p4 AND subject_id=@subject AND org_id=@org AND version_no=@p5
            """, e.State, now.UtcDateTime, e.Action == "adopt", held, id, version) != 1) throw Stale();
    }

    private static CaseDetail ReadDetail(Session s, long id, long? version = null)
    {
        var (identity, head) = Head(s, id, false);
        if (version > head || head == 0) throw Stale();
        return CaseFlow.Detail(identity, History(s, id, version ?? head), s.Actor.UserId);
    }

    private static (CaseIdentity Identity, long Version) Head(Session s, long id, bool write)
    {
        var heads = s.Read($"""
            SELECT {IdentityColumns},c.version_no FROM mkt_ct_case c
            WHERE c.subject_id=@subject AND c.org_id=@org AND c.id=@p0
            """ + (write ? " FOR UPDATE" : ""), r => (Identity(r), r.GetInt64(7)), id);
        return heads.Count == 1 ? heads[0] : throw Denied();
    }

    private static List<CaseStep> History(Session s, long id, long version)
    {
        var steps = s.Read($"""
            SELECT e.actor_id,{EntryColumns}
            FROM mkt_ct_event e JOIN mkt_ct_case c ON c.id=e.case_id
            WHERE c.subject_id=@subject AND c.org_id=@org AND c.id=@p0 AND e.version_no<=@p1 ORDER BY e.version_no
            """, r => new CaseStep(r.GetInt64(0), Entry(r, 1)), id, version);
        if (steps.Count != version) throw Stale();
        return steps;
    }

    private static DateTimeOffset Utc(DbDataReader r, int i) => new(DateTime.SpecifyKind(r.GetDateTime(i), DateTimeKind.Utc));
    private static CaseIdentity Identity(DbDataReader r) =>
        new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), Utc(r, 6));
    private static CaseEntry Entry(DbDataReader r, int i) =>
        new(r.GetInt64(i).ToString(CultureInfo.InvariantCulture), r.GetString(i + 1), "", CaseFlow.Stamp(Utc(r, i + 2)),
            r.GetString(i + 3), r.GetString(i + 4), r.GetString(i + 5), r.GetString(i + 6), r.GetString(i + 7),
            r.GetString(i + 8), r.GetString(i + 9), r.GetString(i + 10), r.GetString(i + 11), r.GetString(i + 12),
            r.GetString(i + 13), Convert.ToString(r.GetValue(i + 14), CultureInfo.InvariantCulture)!);

    private sealed class Session(DbTransaction transaction, Actor actor)
    {
        internal DbTransaction Transaction => transaction;
        internal Actor Actor => actor;

        private DbCommand Command(string sql, object[] args)
        {
            var command = transaction.Connection!.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            void Add(string name, object value)
            {
                var parameter = command.CreateParameter();
                parameter.ParameterName = name;
                parameter.Value = value;
                command.Parameters.Add(parameter);
            }
            Add("@subject", actor.SubjectId);
            Add("@org", actor.OrgId);
            Add("@user", actor.UserId);
            for (int i = 0; i < args.Length; i++) Add("@p" + i, args[i]);
            return command;
        }

        internal List<T> Read<T>(string sql, Func<DbDataReader, T> map, params object[] args)
        {
            using var cmd = Command(sql, args);
            using var reader = cmd.ExecuteReader();
            List<T> result = [];
            while (reader.Read()) result.Add(map(reader));
            return result;
        }

        internal int Write(string sql, params object[] args)
        {
            using var cmd = Command(sql, args);
            return cmd.ExecuteNonQuery();
        }

        internal long Scalar(string sql, params object[] args)
        {
            using var cmd = Command(sql, args);
            return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        }
    }
}
