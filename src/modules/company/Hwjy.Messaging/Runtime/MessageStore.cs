using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text.Json;
using FreeSql;
using Hwjy.Messaging.Contracts;

namespace Hwjy.Messaging;

public sealed record Lease(long Id, string Consumer, string Owner, long Token, int Attempt,
    Message Message, string Digest, string? RequestId);

public sealed class LeaseLostException : Exception;
public sealed class ContentConflictException : Exception;

// Supplied by the composition root for a physically scoped, local queue.
// Implementations lock eligible source rows in the same transaction as the lease.
public interface ILocalQueueScope
{
    long[] Select(IUnitOfWork unit, int take, long? completing);
}

public sealed class MessageStore(IFreeSql main, MessagingOptions options) : IOutboxWriter
{
    public ILocalQueueScope? Scope { get; init; }
    public const string ClaimSql = """
        SELECT id,consumer_key,fencing_token,attempt_count,event_id,event_type,schema_version,
               aggregate_key,business_id,payload,trace_id,digest,request_id
        FROM pub_outbox FORCE INDEX(ix_due)
        WHERE due_at <= UTC_TIMESTAMP(6)
        ORDER BY due_at,id LIMIT @take FOR UPDATE SKIP LOCKED
        """;
    const string Guard = """
        WHERE id=@id AND status='Processing' AND lease_owner=@owner AND fencing_token=@token
          AND lease_until>UTC_TIMESTAMP(6) AND digest=@digest AND consumer_key=@key
        """;

    internal static string Hash(Message message) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(message)));

    private static DbCommand Command(IUnitOfWork unit, string sql, params (string Name, object? Value)[] args)
    {
        var tx = unit.GetOrBeginTransaction(false);
        if (tx?.Connection?.State != ConnectionState.Open)
            throw new InvalidOperationException("Active transaction required");
        var cmd = tx.Connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (name, value) in args)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = "@" + name;
            p.Value = value ?? DBNull.Value;
            cmd.Parameters.Add(p);
        }
        return cmd;
    }

    public void Append(IUnitOfWork unit, Message message, params string[] consumers)
    {
        if (unit.GetOrBeginTransaction(false)?.Connection is not { } connection ||
            unit.Orm.Ado.ConnectionString != main.Ado.ConnectionString ||
            connection.Database != new MySqlConnector.MySqlConnectionStringBuilder(main.Ado.ConnectionString).Database)
            throw new InvalidOperationException("Active main transaction required");
        if (consumers.Length is < 1 or > 64 || consumers.Distinct().Count() != consumers.Length ||
            consumers.Any(string.IsNullOrWhiteSpace) || message.Version < 1 ||
            new[] { message.EventId, message.EventType, message.AggregateKey, message.BusinessId, message.TraceId }
                .Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("Invalid envelope");
        using var payload = JsonDocument.Parse(message.Payload);
        // One statement; a unique non-null anchor rejects re-publication even to a disjoint consumer set.
        var values = consumers.Select((_, i) =>
            $"(@event,@key{i},@type,@version,@aggregate,@business,@payload,@digest,@trace,{(i == 0 ? "@event" : "NULL")},UTC_TIMESTAMP(6),UTC_TIMESTAMP(6),UTC_TIMESTAMP(6))");
        using var insert = Command(unit, """
            INSERT INTO pub_outbox(event_id,consumer_key,event_type,schema_version,aggregate_key,
              business_id,payload,digest,trace_id,event_anchor,next_attempt_at,created_at,updated_at) VALUES
            """ + " " + string.Join(",", values),
            ("event", message.EventId), ("type", message.EventType), ("version", message.Version),
            ("aggregate", message.AggregateKey), ("business", message.BusinessId), ("payload", message.Payload),
            ("digest", Hash(message)), ("trace", message.TraceId));
        for (int i = 0; i < consumers.Length; i++)
        {
            var key = insert.CreateParameter();
            key.ParameterName = "@key" + i;
            key.Value = consumers[i];
            insert.Parameters.Add(key);
        }
        if (insert.ExecuteNonQuery() != consumers.Length) throw new InvalidOperationException("Incomplete fanout");
    }

    private IUnitOfWork Begin()
    {
        var unit = main.CreateUnitOfWork();
        unit.IsolationLevel = IsolationLevel.ReadCommitted;
        try { unit.GetOrBeginTransaction(); return unit; }
        catch { unit.Dispose(); throw; }
    }

    public List<Lease> Claim(string owner, int take)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        using var unit = Begin();
        var claimed = new List<Lease>();
        var size = Math.Clamp(take, 1, options.BatchSize);
        var sql = ClaimSql;
        var args = new List<(string, object?)> { ("take", size) };
        if (Scope != null)
        {
            var ids = Scope.Select(unit, size, null);
            if (ids.Length == 0) return claimed;
            var names = ids.Select((id, i) => $"candidate{i}").ToArray();
            for (int i = 0; i < ids.Length; ++i) args.Add((names[i], ids[i]));
            sql = sql.Replace("WHERE due_at", $"WHERE id IN (@{string.Join(",@", names)}) AND due_at");
        }
        using (var cmd = Command(unit, sql, args.ToArray()))
        using (var r = cmd.ExecuteReader())
            while (r.Read())
                claimed.Add(new(r.GetInt64(0), r.GetString(1), owner, r.GetInt64(2) + 1, r.GetInt32(3) + 1,
                    new(r.GetString(4), r.GetString(5), r.GetInt32(6), r.GetString(7), r.GetString(8),
                        r.GetString(9), r.GetString(10)), r.GetString(11), r.IsDBNull(12) ? null : r.GetString(12)));
        foreach (var lease in claimed)
        {
            using var update = Command(unit, """
                UPDATE pub_outbox SET status='Processing',lease_owner=@owner,
                lease_until=TIMESTAMPADD(MICROSECOND,@duration,UTC_TIMESTAMP(6)),
                fencing_token=fencing_token+1,attempt_count=attempt_count+1,updated_at=UTC_TIMESTAMP(6)
                WHERE id=@id AND fencing_token=@prev AND due_at<=UTC_TIMESTAMP(6)
                """, ("duration", options.LeaseMs * 1000L), ("owner", owner), ("id", lease.Id), ("prev", lease.Token - 1));
            if (update.ExecuteNonQuery() != 1) throw new LeaseLostException();
        }
        unit.Commit();
        return claimed;
    }

    // Lock first. MySQL evaluates UTC_TIMESTAMP at statement start, before a possible lock wait.
    private static int Change(IUnitOfWork unit, Lease lease, string changes, (string, object?)[] args, bool firstSubmission = false)
    {
        using var row = Command(unit, "SELECT id FROM pub_outbox WHERE id=@id FOR UPDATE", ("id", lease.Id));
        if (row.ExecuteScalar() == null) return 0;
        using var cmd = Command(unit, "UPDATE pub_outbox SET updated_at=UTC_TIMESTAMP(6)," + changes + " " + Guard +
            (firstSubmission ? " AND request_id IS NULL" : ""),
            [("id", lease.Id), ("owner", lease.Owner), ("token", lease.Token), ("digest", lease.Digest),
             ("key", lease.Consumer), .. args]);
        return cmd.ExecuteNonQuery();
    }

    private int Transition(Lease lease, string changes, params (string, object?)[] args)
    {
        using var unit = Begin();
        int n = Change(unit, lease, changes, args);
        unit.Commit();
        return n;
    }

    public int Renew(Lease lease) => Transition(lease,
        "lease_until=TIMESTAMPADD(MICROSECOND,@duration,UTC_TIMESTAMP(6))", ("duration", options.LeaseMs * 1000L));

    public int StartSubmission(Lease lease, string request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request);
        using var unit = Begin();
        var n = Change(unit, lease, "request_id=@request,external_state='Submitting'",
            [("request", request)], firstSubmission: true);
        unit.Commit();
        return n;
    }

    public int Fail(Lease lease, Failure failure)
    {
        var retry = (failure is Failure.Transient or Failure.UnknownResult) && lease.Attempt <= options.MaxRetries;
        return Transition(lease, """
            status=@state,lease_owner=NULL,lease_until=NULL,
            next_attempt_at=TIMESTAMPADD(MICROSECOND,@delay,UTC_TIMESTAMP(6)),
            external_state=IF(request_id IS NULL,NULL,IF(@code='Rejected','Rejected','Awaiting')),
            last_error_code=@code,last_error_message=@reason
            """, ("state", retry ? "Retry" : "NeedsReview"), ("delay", options.Delay(lease.Attempt) * 1000L),
            ("code", failure.ToString()), ("reason", retry ? "Retry scheduled" : "Manual verification required"));
    }

    private static bool Record(IUnitOfWork unit, Lease lease)
    {
        var m = lease.Message;
        if (Hash(m) != lease.Digest) throw new ContentConflictException();
        using var insert = Command(unit, """
            INSERT INTO pub_inbox(event_id,consumer_key,event_type,schema_version,aggregate_key,digest,trace_id,processed_at)
            VALUES(@event,@key,@type,@version,@aggregate,@digest,@trace,UTC_TIMESTAMP(6))
            """, ("event", m.EventId), ("key", lease.Consumer), ("type", m.EventType), ("version", m.Version),
            ("aggregate", m.AggregateKey), ("digest", lease.Digest), ("trace", m.TraceId));
        try { insert.ExecuteNonQuery(); return true; }
        catch (DbException e) when ((e is MySqlConnector.MySqlException { Number: 1062 } || e.SqlState == "23000")
                                    && e.Message.Contains("ux_receipt", StringComparison.Ordinal))
        {
            using var existing = Command(unit, "SELECT digest FROM pub_inbox WHERE event_id=@event AND consumer_key=@key",
                ("event", m.EventId), ("key", lease.Consumer));
            if (existing.ExecuteScalar() as string != lease.Digest) throw new ContentConflictException();
            return false;
        }
    }

    public Task<bool> CompleteAsync(Lease lease, ILocalConsumer handler, CancellationToken ct)
    {
        if (handler.Key != lease.Consumer || !handler.Supports(lease.Message.EventType, lease.Message.Version))
            throw new BusinessRejectedException();
        return CommitAsync(lease, handler, ct);
    }

    internal async Task<bool> CommitAsync(Lease lease, ILocalConsumer? handler, CancellationToken ct)
    {
        using var unit = Begin();
        if (Scope != null && !Scope.Select(unit, 1, lease.Id).Contains(lease.Id))
            throw new LeaseLostException();
        bool fresh = Record(unit, lease);
        if (fresh && handler != null) await handler.ApplyAsync(unit, lease.Message, ct);
        ct.ThrowIfCancellationRequested();
        int n = Change(unit, lease, """
            status='Succeeded',completed_at=UTC_TIMESTAMP(6),lease_until=NULL,lease_owner=NULL,
            external_state=IF(request_id IS NULL,NULL,'Confirmed'),last_error_code=NULL,last_error_message=NULL
            """, []);
        if (n == 0)
        {
            if (fresh) throw new LeaseLostException();
            using var done = Command(unit, """
                SELECT 1 FROM pub_outbox WHERE id=@id AND status='Succeeded' AND digest=@digest
                AND consumer_key=@key AND fencing_token=@token
                """, ("id", lease.Id), ("digest", lease.Digest), ("key", lease.Consumer), ("token", lease.Token));
            if (done.ExecuteScalar() == null) throw new LeaseLostException();
        }
        unit.Commit();
        return fresh;
    }
}
