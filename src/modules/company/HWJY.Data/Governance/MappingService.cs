using HWJY.Collector.Core;
using HWJY.Data.Contracts;
using System.Text.Json;

namespace HWJY.Data;

internal sealed class MappingService(LocalData data, Actor actor) : ITestMapping
{
    private static void Lock(Sql db)
    {
        if (db.Number("SELECT COUNT(*) FROM pub_worker_lease WHERE resource_key='goods' FOR UPDATE") != 1)
            throw new InvalidOperationException("G1.Fence");
    }

    internal static bool Overlaps(DateTime start, DateTime? end, DateTime otherStart, DateTime? otherEnd)
        => (!end.HasValue || otherStart < end) && (!otherEnd.HasValue || start < otherEnd);

    internal static void ValidateInterval(Sql db, Observation row, DateTime at)
    {
        var history = db.Read("""
            SELECT valid_from,valid_to FROM mdm_product_mapping
            WHERE source_object_id=@p0 AND source_key=@p1 ORDER BY valid_from FOR UPDATE
            """, r => (From: r.GetDateTime(0), Until: r.IsDBNull(1) ? (DateTime?)null : r.GetDateTime(1)), row.ObjectId, row.Key);
        DateTime? priorEnd = null;
        foreach (var interval in history)
        {
            var end = interval.Until ?? at;
            if (end <= interval.From || (priorEnd.HasValue && priorEnd > interval.From) || Overlaps(interval.From, end, at, null))
                throw new InvalidOperationException("G1.Overlap");
            priorEnd = end;
        }
    }

    private Revision? Replay(Sql db, Guid request, string digest)
    {
        var previous = db.Read("""
            SELECT id,product_id,request_digest FROM mdm_mapping_revision
            WHERE subject_id=@p0 AND org_id=@p1 AND actor=@p2 AND request_key=@p3
            """, r => (Version: r.GetInt64(0), Target: r.GetInt64(1), Digest: r.GetString(2)),
            actor.Subject, actor.Org, actor.User, request.ToString("D")).SingleOrDefault();
        if (previous.Version == 0) return null;
        if (previous.Digest != digest) throw new InvalidOperationException("G1.Conflict");
        return new(previous.Version.ToString(), previous.Target.ToString());
    }

    private Revision Committed(Revision result)
    {
        // The revision is already durable. Reconciliation is repeatable by command retry or Drain.
        try { new Projector(data).Reconcile(); }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Console.Error.WriteLine($"G1.RecoveryPending revision={result.Version} cause={error.GetType().Name}");
            return result with { RecoveryPending = true };
        }
        return result;
    }

    public Revision Change(ChangeInput input, Guid request)
    {
        var cfg = data.Settings;
        string digest;
        using (var check = data.Main())
        {
            actor.Require(check, cfg.Org, "change", "product", "activity");
            if (request == Guid.Empty || input == null || input.Action is not ("bind" or "unbind"))
                throw new ArgumentException("G1.Input");
            Guard.Text(input.Basis, 128, true); Guard.Text(input.Name, 100, true); Guard.Text(input.Code, 48, true);
            Guard.Text(input.ProductKey, 256, true); Guard.Text(input.ActivityKey, 256, true);
            digest = Digests.Hash(JsonSerializer.Serialize(input));
            if (Replay(check, request, digest) is { } previous) return Committed(previous);
        }
        if (!long.TryParse(input.ExpectedRevision, out var revision) || revision < 0) throw new ArgumentException("G1.Input");
        var reader = new PublishedReader(data);
        var pair = new[] { (Alias: "product", Key: input.ProductKey), (Alias: "activity", Key: input.ActivityKey) }
            .Select(x => (x.Alias, x.Key, ObjectId: cfg.Sources.Single(p => p.Alias == x.Alias).Objects.Single(o => o.Name == "Product").Id))
            .ToArray();
        // A withdrawn key is still owned by its effective mapping. Never invent a replacement observation.
        var rows = input.Action == "bind" ? pair.Select(x =>
            reader.Current(x.Alias)?.Rows("Product").SingleOrDefault(r => r.Key == x.Key && r.ObjectId == x.ObjectId)
            ?? throw new InvalidOperationException("G1.Missing")).ToArray() : Array.Empty<Observation>();
        var result = data.Transact(db =>
        {
            Lock(db);
            actor.Require(db, cfg.Org, "change", "product", "activity");
            if (Replay(db, request, digest) is { } previous) return previous;
            if (Projector.Revision(db) != revision) throw new InvalidOperationException("G1.Stale");
            if (input.Action == "bind" && db.Number("SELECT COUNT(*) FROM base_dict WHERE Id IN (@p0,@p1) AND Enabled=1 AND IsDeleted=0", cfg.Uom, cfg.Category) != 2)
                throw new InvalidOperationException("G1.Dictionary");
            var at = db.Read("SELECT UTC_TIMESTAMP(6)", r => r.GetDateTime(0)).Single();
            foreach (var row in rows)
            {
                if (db.Number("""
                    SELECT COUNT(*) FROM std_projection_applied a
                    WHERE a.visible=1 AND a.scope_version_id=(SELECT scope_version_id FROM std_projection_applied
                      WHERE visible=1 AND projector_id=a.projector_id ORDER BY publish_seq DESC,mapping_version DESC LIMIT 1)
                      AND a.inputs->>'$.Product'=@p0
                    """, row.Version.ToString()) == 0) throw new InvalidOperationException("G1.Stale");
                ValidateInterval(db, row, at);
            }
            var target = db.Number("SELECT id FROM mdm_product WHERE subject_id=@p0 AND org_id=@p1 AND product_code=@p2 AND product_name=@p3",
                actor.Subject, actor.Org, input.Code, input.Name);
            // Only a complete pair can be reassigned. Neither side may be silently split off.
            var active = db.Read("""
                SELECT m.source_object_id,m.source_key,m.product_id,p.org_id,p.subject_id,m.mapping_version
                FROM mdm_product_mapping m JOIN mdm_product p ON p.id=m.product_id
                WHERE m.valid_to IS NULL AND (m.product_id=@p0 OR
                    (m.source_object_id=@p1 AND m.source_key=@p2) OR (m.source_object_id=@p3 AND m.source_key=@p4))
                FOR UPDATE OF m
                """, r => (ObjectId:r.GetInt64(0), Key:r.GetString(1), Target:r.GetInt64(2), Org:r.GetInt64(3),
                    Subject:r.GetInt64(4), Version:r.GetInt64(5)), target, pair[0].ObjectId, pair[0].Key, pair[1].ObjectId, pair[1].Key);
            if (active.Any(x => x.Org != actor.Org || x.Subject != actor.Subject)) throw new UnauthorizedAccessException();
            if (active.Count > 0 && (active.Count != 2 || active[0].Target != active[1].Target ||
                active[0].Version != active[1].Version || pair.Any(x => !active.Any(y => y.ObjectId == x.ObjectId && y.Key == x.Key)) ||
                db.Number("SELECT COUNT(*) FROM mdm_product_mapping WHERE product_id=@p0 AND valid_to IS NULL", active[0].Target) != 2))
                throw new InvalidOperationException("G1.Pair");
            if (input.Action == "unbind" && (active.Count != 2 || active[0].Target != target))
                throw new InvalidOperationException("G1.Stale");
            if (target == 0 && input.Action == "bind")
            {
                db.Write("""
                    INSERT INTO mdm_product(product_code,product_name,base_uom_id,category_id,subject_id,org_id,status,row_ver,approved_by,evidence_ref)
                    VALUES(@p0,@p1,@p2,@p3,@p4,@p5,'LocalTest',1,@p6,@p7)
                    """, input.Code, input.Name, cfg.Uom, cfg.Category, actor.Subject, actor.Org, actor.User, input.Basis);
                target = db.Number("SELECT LAST_INSERT_ID()");
            }
            if (target == 0) throw new InvalidOperationException("G1.Missing");
            long next = checked(revision + 1);
            db.Write("""
                INSERT INTO mdm_mapping_revision(id,subject_id,org_id,actor,request_key,request_digest,action,evidence_ref,effective_at,product_id)
                VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9)
                """, next, actor.Subject, actor.Org, actor.User, request.ToString("D"), digest, input.Action, input.Basis, at, target);
            foreach (var item in pair)
            {
                if (active.Count != 0 && db.Write("""
                    UPDATE mdm_product_mapping SET valid_to=@p0
                    WHERE source_object_id=@p1 AND source_key=@p2 AND valid_to IS NULL AND product_id=@p3 AND mapping_version=@p4
                    """, at, item.ObjectId, item.Key, active[0].Target, active[0].Version) != 1)
                    throw new InvalidOperationException("G1.Stale");
                if (input.Action == "unbind") continue;
                var row = rows.Single(x => x.ObjectId == item.ObjectId);
                db.Write("""
                        INSERT INTO mdm_product_mapping(source_object_id,source_key,product_id,mapping_version,valid_from,approved_by,
                            evidence_ref,scope_version_id,observation_id) VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8)
                        """, row.ObjectId, row.Key, target, next, at, actor.User, input.Basis, row.Version, row.Id);
            }
            return new Revision(next.ToString(), target.ToString());
        });
        return Committed(result);
    }

    public string Resolve(AuditInput input, Guid request, bool sandbox=false)
    {
        if (request == Guid.Empty || input.Action is not ("handle" or "review")) throw new ArgumentException("G1.Input");
        Guard.Text(input.Evidence, 128, true);
        if (sandbox && !System.Text.RegularExpressions.Regex.IsMatch(input.Evidence,"^[a-zA-Z0-9_-]{3,64}$")) throw new ArgumentException();
        return data.Transact(db =>
        {
            Lock(db);
            var id = Guard.Id(input.Id);
            var key = request.ToString("D");
            var handle = input.Action == "handle";
            var objectId = db.Number("SELECT source_object_id FROM dq_issue WHERE id=@p0 FOR UPDATE", id);
            var source = data.Settings.Sources.SingleOrDefault(p => p.Objects.Any(o => o.Id == objectId))?.Alias;
            if (!sandbox && source is "product" or "activity") actor.Require(db, data.Settings.Org, "resolve", source);
            else if (sandbox && source != null && data.Extended && data.Managed(source))
                new Queries(data,actor).Scope(db,handle ? "handle" : "review",source);
            else throw new UnauthorizedAccessException();
            var scope = IssueScope.Predicate(data, actor, source);
            if (db.Number("SELECT COUNT(*) FROM dq_issue WHERE id=@p0 AND " + scope, id) != 1)
                throw new UnauthorizedAccessException();
            // Detect a key collision without returning data about any other record.
            if (db.Number("""
                SELECT COUNT(*) FROM dq_issue WHERE
                ((handled_by=@p0 AND handle_key=@p1) OR (reviewer_id=@p0 AND review_key=@p1)) AND id<>@p2
                """, actor.User, key, id) != 0) throw new InvalidOperationException("G1.Conflict");
            var previous = db.Read("""
                SELECT handled_by=@p0 AND handle_key=@p1,evidence_ref,review_ref FROM dq_issue
                WHERE id=@p2 AND ((handled_by=@p0 AND handle_key=@p1) OR (reviewer_id=@p0 AND review_key=@p1)) AND
                """ + " " + scope, r => (Handled:r.GetBoolean(0), First:Sql.Optional(r, 1), Second:Sql.Optional(r, 2)),
                actor.User, key, id).SingleOrDefault();
            if (previous.First != null)
                return previous.Handled == handle && (handle ? previous.First : previous.Second) == input.Evidence
                    ? input.Id : throw new InvalidOperationException("G1.Conflict");
            var count = db.Write((handle ? """
                UPDATE dq_issue SET state='Handled',owner_id=@p0,handled_by=@p0,evidence_ref=@p1,handle_key=@p2,
                  resolution_code='LocalCheck',handled_at=UTC_TIMESTAMP(6) WHERE id=@p3 AND state='Pending'
                """ : """
                UPDATE dq_issue SET state='Reviewed',reviewer_id=@p0,review_ref=@p1,review_key=@p2,resolved_at=UTC_TIMESTAMP(6)
                  WHERE id=@p3 AND state='Handled' AND handled_by<>@p0
                """) + " AND source_object_id=@p4 AND " + scope, actor.User, input.Evidence, key, id, objectId);
            if (count != 1) throw new InvalidOperationException("G1.Stale");
            return input.Id;
        });
    }
}
