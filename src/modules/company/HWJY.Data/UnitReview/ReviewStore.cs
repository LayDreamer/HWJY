using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HWJY.Data.Contracts;
using Yitter.IdGenerator;

namespace HWJY.Data.UnitReview;

internal sealed record ReviewLine(long Id, UnitFact Fact, ReviewState State);
internal sealed class ReviewStore(Sql db, long actor, long org, long subject)
{
    private static string Encode<T>(T value) => JsonSerializer.Serialize(value);
    private static T Decode<T>(string raw) => JsonSerializer.Deserialize<T>(raw) ?? throw new ReviewFault("Unavailable");
    private static long ParseId(string? value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long id) && id > 0 &&
        id.ToString() == value ? id : throw new ReviewFault("Input");

    // Limit this local adapter to the two complete fictional publications. Never total partial grants.
    // Require menu, action AND both instances on one active role, even on a cached permission hit.
    internal ReviewScope Require(string action, bool write)
    {
        if (write && db.Read("""
            SELECT role_id FROM std_ur_scope WHERE org_id=@p0 AND subject_id=@p1
            ORDER BY role_id,source_instance LIMIT 1 FOR UPDATE
            """, r => r.GetInt64(0), org, subject).Count != 1) throw new ReviewFault("Scope");
        var allowed = db.Read("""
            SELECT a.Path FROM base_user u
            JOIN base_org o ON u.OrgId=o.Id AND o.Enabled=1 AND o.IsDeleted=0 AND COALESCE(o.TenantId,0)=0
            JOIN base_user_org uo ON uo.UserId=u.Id AND uo.OrgId=o.Id
            JOIN base_user_role ur ON ur.UserId=u.Id
            JOIN base_role r ON r.Id=ur.RoleId AND r.DataScope=3 AND r.IsDeleted=0 AND COALESCE(r.TenantId,0)=0
            JOIN std_ur_scope sa ON sa.role_id=r.Id AND sa.org_id=o.Id AND sa.subject_id=@p2 AND sa.source_instance='SYN-A' AND sa.enabled=1
            JOIN std_ur_scope sb ON sb.role_id=r.Id AND sb.org_id=o.Id AND sb.subject_id=@p2 AND sb.source_instance='SYN-B' AND sb.enabled=1
            JOIN base_role_permission rm ON rm.RoleId=r.Id AND rm.PermissionId=740403000000100
            JOIN base_permission m ON m.Id=rm.PermissionId AND m.Enabled=1 AND m.IsDeleted=0
            JOIN base_role_permission rp ON rp.RoleId=r.Id
            JOIN base_permission p ON p.ParentId=m.Id AND p.Id=rp.PermissionId AND p.Enabled=1 AND p.IsDeleted=0
            JOIN base_permission_api pa ON pa.PermissionId=p.Id
            JOIN base_api a ON a.Id=pa.ApiId AND a.Enabled=1 AND a.IsDeleted=0 AND a.HttpMethods='POST'
            WHERE u.Id=@p0 AND u.OrgId=@p1 AND u.Enabled=1 AND u.IsDeleted=0 AND COALESCE(u.TenantId,0)=0
              AND a.Path LIKE '/api/admin/unit-review/%'
              AND p.Code=CONCAT('api:admin:unit-review:',SUBSTRING_INDEX(a.Path,'/',-1))
            FOR SHARE
            """, r => r.GetString(0).Split('/')[^1], actor, org, subject).Distinct().Order().ToArray();
        if (!allowed.Contains(action) || !allowed.Contains("scope") || !allowed.Contains("board"))
            throw new ReviewFault("Scope");
        return new(subject.ToString(), org.ToString(), subject == 401 ? "甲组织" : "乙组织", allowed);
    }

    // Original 15 rows or separate A01 publication of 19. Fetch one extra row to reject drift.
    private List<ReviewLine> Lines(long? id = null, bool locking = false)
    {
        var result = db.Read("""
            SELECT id, original, current_result, revision, state, source_instance, company, source_key, batch_id, source_version
            FROM std_ur_line WHERE subject_id=@p0 AND org_id=@p1 AND (@p2 IS NULL OR id=@p2)
            ORDER BY source_instance,source_key LIMIT 20
            """ + (locking ? " FOR UPDATE" : ""), r =>
        {
            var f = Decode<UnitFact>(r.GetString(1));
            var state = Decode<ReviewState>(r.GetString(2));
            if (f.SubjectId != subject.ToString() || f.OrgId != org.ToString() ||
                state.Version != r.GetInt32(3) || state.Status != r.GetString(4) ||
                f.SourceInstance is not ("SYN-A" or "SYN-B") || f.SourceInstance != r.GetString(5) ||
                f.Company != r.GetString(6) || f.SourceKey != r.GetString(7) || f.BatchId != r.GetString(8) ||
                f.SourceVersion != r.GetString(9) || f.Company != (subject == 401 ? "SYN-CO-01" : "SYN-CO-02"))
                throw new ReviewFault("Unavailable");
            return new ReviewLine(r.GetInt64(0), f, state);
        }, subject, org, id);
        var publication = UnitEngine.Samples(subject.ToString(), org.ToString(), subject == 402);
        if ((id == null && result.Count != 0 && result.Count != publication.Count) ||
            result.Any(x => !publication.Contains(x.Fact))) throw new ReviewFault("Unavailable");
        return result;
    }

    internal ReviewBoard Board(ReviewFilter q)
    {
        if (q.Page is < 1 or > 100000 || q.Size is < 1 or > 100 ||
            q.SourceInstance?.Length > 32 || q.BatchId?.Length > 48 || q.Reason?.Length > 48)
            throw new ReviewFault("Input");
        var all = Lines();
        var selected = all.Where(x => (string.IsNullOrEmpty(q.SourceInstance) || q.SourceInstance == x.Fact.SourceInstance) &&
            (string.IsNullOrEmpty(q.BatchId) || q.BatchId == x.Fact.BatchId) &&
            (string.IsNullOrEmpty(q.Reason) || q.Reason == x.State.Result.Reason)).ToList();
        var verified = selected.Where(x => x.State.Result.StandardQuantity.HasValue).ToList();
        var totals = verified.GroupBy(x => new { x.State.Result.ProductId, x.State.Result.StandardUnit, x.Fact.SourceInstance })
            .Select(g => new ReviewTotal(g.Key.ProductId!, ReviewState.Number(g.Sum(x => x.State.Result.StandardQuantity))!,
                g.Key.StandardUnit!, g.Key.SourceInstance)).ToArray();
        return new(selected.Count, verified.Count, selected.Count - verified.Count, totals,
            all.Select(x => x.Fact.SourceInstance).Distinct().ToArray(),
            all.Select(x => x.State.Result.Reason).OfType<string>().Distinct().ToArray(),
            all.Select(x => x.Fact.BatchId).Distinct().ToArray(),
            selected.Skip((q.Page - 1) * q.Size).Take(q.Size).Select(x => x.State.View(x.Id, x.Fact, actor)).ToList());
    }

    internal ReviewDetail Detail(ReviewKey q)
    {
        var line = Lines(ParseId(q.Id)).SingleOrDefault() ?? throw new ReviewFault("Missing");
        var history = db.Read("""
            SELECT revision,action_name,at_utc,evidence_ref,decision,before_result,after_result
            FROM std_ur_event WHERE line_id=@p0 AND revision<=@p1 ORDER BY revision DESC
            """, r => new ReviewEvent(r.GetInt32(0), r.GetString(1), Sql.Utc(r, 2)!.Replace(' ', 'T') + "Z",
                Sql.Optional(r, 3), Sql.Optional(r, 4),
                r.IsDBNull(5) ? null : Decode<ReviewState>(r.GetString(5)).View(line.Id, line.Fact, actor),
                Decode<ReviewState>(r.GetString(6)).View(line.Id, line.Fact, actor)), line.Id, line.State.Version);
        if (history.Count != line.State.Version) throw new ReviewFault("Unavailable");
        return new(line.State.View(line.Id, line.Fact, actor), history);
    }

    internal ReviewRow Lookup(ReviewLookup q)
    {
        if (q.SubjectId != subject.ToString()) throw new ReviewFault("Scope");
        if (q.Version is <= 0) throw new ReviewFault("Input");
        var line = Lines().SingleOrDefault(x => x.Fact.SourceInstance == q.SourceInstance && x.Fact.SourceKey == q.SourceKey)
            ?? throw new ReviewFault("Missing");
        var f = line.Fact;
        if (f.ProductCode != q.ProductCode || f.Unit != q.Unit || f.BatchId != q.BatchId ||
            (q.Quantity == null ? f.Quantity != null :
                !System.Text.RegularExpressions.Regex.IsMatch(q.Quantity, @"\A[+-]?[0-9]{1,14}(\.[0-9]{1,4})?\z") ||
                !decimal.TryParse(q.Quantity, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var qty) || qty != f.Quantity) ||
            (q.OccurredAt == null ? f.OccurredAt != null :
                !System.Text.RegularExpressions.Regex.IsMatch(q.OccurredAt, @"\A\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(\.\d{1,7})?(Z|[+-]\d\d:\d\d)\z") ||
                !DateTimeOffset.TryParse(q.OccurredAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ||
                at != f.OccurredAt)) throw new ReviewFault("Missing");
        if (q.Version == null) return line.State.View(line.Id, f, actor);
        return Detail(new(q.OrgId, line.Id.ToString())).History.SingleOrDefault(x => x.Version == q.Version)?.After
            ?? throw new ReviewFault("Missing");
    }

    internal ReviewReceipt Execute(Guid key, string action, ReviewCommand? input)
    {
        var request = key.ToString("D");
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Encode(new { subject, org, actor, action, input }))));
        // Require() already holds the organization fence. Receipts are append-only.
        var previous = db.Read("""
            SELECT digest,receipt FROM std_ur_command
            WHERE subject_id=@p0 AND org_id=@p1 AND actor=@p2 AND request_key=@p3 FOR SHARE
            """, r => (Digest:r.GetString(0), Receipt:r.GetString(1)), subject, org, actor, request).SingleOrDefault();
        if (previous.Digest != null)
            return previous.Digest == digest ? Decode<ReviewReceipt>(previous.Receipt) : throw new ReviewFault("Conflict");

        ReviewReceipt receipt;
        long? id = null;
        if (input == null && action == "import") receipt = Import(request);
        else
        {
            if (input == null || !new ReviewValidator().Validate(input).IsValid) throw new ReviewFault("Input");
            id = ParseId(input.Id);
            var line = Lines(id, true).SingleOrDefault() ?? throw new ReviewFault("Missing");
            var next = line.State.Advance(line.Fact, action, input, actor);
            if (db.Write("""
                UPDATE std_ur_line SET current_result=@p0, revision=@p1,state=@p2,reason=@p3
                WHERE subject_id=@p4 AND org_id=@p5 AND id=@p6 AND revision=@p7
                """, Encode(next), next.Version, next.Status, next.Result.Reason, subject, org, id, line.State.Version) != 1)
                throw new ReviewFault("Stale");
            Audit(line.Id, action, request, input.EvidenceRef, input.Decision, line.State, next);
            receipt = new(1, next.Version, next.Status);
        }
        db.Write("""
            INSERT INTO std_ur_command(subject_id,org_id,actor,request_key,action_name,line_id,digest,receipt,at_utc)
            VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,UTC_TIMESTAMP(6))
            """, subject, org, actor, request, action, id, digest, Encode(receipt));
        return receipt;
    }

    private ReviewReceipt Import(string request)
    {
        var existing = Lines(null, true);
        int count = 0;
        foreach (var f in UnitEngine.Samples(subject.ToString(), org.ToString(), subject == 402))
        {
            var prior = existing.SingleOrDefault(x => x.Fact.SourceInstance == f.SourceInstance &&
                x.Fact.Company == f.Company && x.Fact.SourceKey == f.SourceKey);
            if (prior != null)
            {
                if (prior.Fact != f) throw new ReviewFault("Conflict");
                continue;
            }
            var id = YitIdHelper.NextId();
            var initial = ReviewState.Initial(f);
            db.Write("""
                INSERT INTO std_ur_line(id,subject_id,org_id,source_instance,company,source_key,batch_id,source_version,
                    original,revision,state,reason,current_result)
                VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,1,@p9,@p10,@p11)
                """, id, subject, org, f.SourceInstance, f.Company, f.SourceKey, f.BatchId, f.SourceVersion,
                Encode(f), initial.Status, initial.Result.Reason, Encode(initial));
            Audit(id, "import", request, f.EvidenceRef, null, null, initial);
            count++;
        }
        return new(count, 1, "Imported");
    }

    private void Audit(long id, string action, string request, string? evidence, string? decision,
        ReviewState? before, ReviewState after) =>
        db.Write("""
            INSERT INTO std_ur_event(line_id,revision,actor,action_name,evidence_ref,decision,before_result,
                after_result,at_utc,request_key) VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,UTC_TIMESTAMP(6),@p8)
            """, id, after.Version, actor, action, evidence, decision, before == null ? null : Encode(before),
            Encode(after), request);
}
