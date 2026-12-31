using MySqlConnector;
using HWJY.Collector.Core;
using System.Text.Json;

namespace Nanda.Segments;

internal sealed class Journal(MySqlConnection db, Plan plan, long run)
{
    readonly string fingerprint = plan.Fingerprint, boundary = plan.Boundary;
    MySqlTransaction? tx;
    internal int Epoch { get; private set; }
    internal long Prior { get; private set; }
    internal int Reused { get; private set; }
    MySqlCommand Command(string sql, params object[] values)
    {
        var q = new MySqlCommand(sql, db, tx) { CommandTimeout = 60 };
        q.Parameters.AddWithValue("@r", run);
        q.Parameters.AddWithValue("@e", Epoch);
        q.Parameters.AddWithValue("@config", fingerprint);
        q.Parameters.AddWithValue("@scope", boundary);
        q.Parameters.AddWithValue("@lease", plan.Limits.Lease);
        for (int i = 0; i < values.Length; i++) q.Parameters.AddWithValue("@v" + i, values[i]);
        return q;
    }
    long Count(string sql, params object[] values)
    {
        using var q = Command(sql, values);
        return Convert.ToInt64(q.ExecuteScalar());
    }
    void Write(string sql, params object[] values)
    {
        using var q = Command(sql, values);
        if (q.ExecuteNonQuery() != 1) throw new InvalidDataException("Fence");
    }
    void Atomic(Action action)
    {
        using var t = db.BeginTransaction();
        tx = t;
        try { action(); t.Commit(); }
        finally { tx = null; }
    }
    const string Live = "run_id=@r AND epoch=@e AND expires>utc_timestamp(6) AND deadline>utc_timestamp(6) AND state='Running'";
    void Lock(bool publish = false)
    {
        long head = Count("""
            SELECT IF(config=@config AND boundary=@scope AND valid_until>utc_timestamp(6) AND stopped=0
                AND (@v0=0 OR permit=1),published,-1) FROM ods_control WHERE slot=1 FOR UPDATE
            """, publish ? 1 : 0);
        if (head < 0 || head != Prior) throw new InvalidDataException("Authority");
        if (Count("SELECT epoch FROM ods_run WHERE " + Live + " FOR UPDATE") != Epoch)
            throw new InvalidDataException("Fence");
    }
    internal Receipt? Claim(int parts)
    {
        if (run <= 0 || db.Database != "hwjy_g103_ods") throw new InvalidDataException("Target");
        Receipt? found = null;
        Atomic(() =>
        {
            using (var q = Command("SELECT published,config=@config AND boundary=@scope AND valid_until>utc_timestamp(6) AND stopped=0 FROM ods_control WHERE slot=1 FOR UPDATE"))
            using (var r = q.ExecuteReader())
            {
                if (!r.Read() || !r.GetBoolean(1)) throw new InvalidDataException("Authority");
                Prior = r.GetInt64(0);
            }
            if (Prior != 0 && Count("SELECT COUNT(*) FROM ods_run WHERE run_id=@v0 AND state='Published' AND stream_hash=@scope", Prior) != 1)
                throw new InvalidDataException("Boundary");
            using (var q = Command("""
                SELECT prior_id,epoch,state,config=@config AND parts=@v0,total,digest,
                  (SELECT COUNT(*) FROM ods_page WHERE run_id=@r),(SELECT IFNULL(SUM(bytes),0) FROM ods_page WHERE run_id=@r)
                FROM ods_run WHERE run_id=@r FOR UPDATE
                """, parts))
            using (var r = q.ExecuteReader())
            {
                if (r.Read())
                {
                    if (!r.GetBoolean(3)) throw new InvalidDataException("Config");
                    if (r.GetString(2) == "Published")
                    {
                        found = new(run, r.GetInt64(0), parts, r.GetInt32(6), r.GetInt32(4), r.GetInt64(7), r.GetString(5), true);
                        return;
                    }
                    if (r.GetInt64(0) != Prior) throw new InvalidDataException("Superseded");
                    Epoch = r.GetInt32(1);
                }
            }
            if (Epoch == 0)
                Write("""
                    INSERT INTO ods_run(run_id,prior_id,config,stream_hash,started,deadline,epoch,expires,state,parts)
                    VALUES(@r,@v0,@config,@scope,utc_timestamp(6),timestampadd(second,@v1,utc_timestamp(6)),1,
                    timestampadd(second,@lease,utc_timestamp(6)),'Running',@v2)
                    """, Prior, plan.Limits.Seconds, parts);
            else
                Write("""
                    UPDATE ods_run SET epoch=epoch+1,state='Running',expires=timestampadd(second,@lease,utc_timestamp(6))
                    WHERE run_id=@r AND epoch=@e AND epoch<@v0 AND expires<=utc_timestamp(6) AND deadline>utc_timestamp(6)
                    """, plan.Limits.Attempts);
            Epoch++;
        });
        return found;
    }
    void Renew() => Write("UPDATE ods_run SET expires=timestampadd(second,@lease,utc_timestamp(6)) WHERE " + Live);
    internal void Fail(string error)
    {
        using var q = Command("UPDATE ods_run SET state='Paused',error_code=@v0,expires=utc_timestamp(6) WHERE " + Live, error);
        q.ExecuteNonQuery();
    }
    internal void Save(Part part, Slice s, int bytes, string hash)
    {
        Atomic(() =>
        {
            Lock();
            var rows = s.Data.Rows;
            if (Count("SELECT COUNT(*) FROM ods_page WHERE run_id=@r AND part=@v0 AND seq=@v1", part.Number, s.Page) > 0)
            {
                if (Count("SELECT COUNT(*) FROM ods_page WHERE run_id=@r AND part=@v0 AND seq=@v1 AND cursor_id=@v2 AND n=@v3 AND digest=@v4 AND bytes=@v5",
                    part.Number, s.Page, s.Last, rows.Length, hash, bytes) != 1) throw new InvalidDataException("SnapshotDrift");
                Reused++;
            }
            else
            {
                Write("INSERT INTO ods_page VALUES(@r,@v0,@v1,@v2,@v3,@v4,@v5,@e)", part.Number, s.Page, s.Last, rows.Length, bytes, hash);
                using var q = Command("INSERT INTO ods_item(run_id,obj,pk,part,seq,body) VALUES " +
                    string.Join(',', rows.Select((_, i) => $"(@r,@v0,@k{i},@v1,@v2,@b{i})")), part.Table.Name, part.Number, s.Page);
                for (int i = 0; i < rows.Length; i++)
                {
                    using var doc = JsonDocument.Parse(rows[i]);
                    q.Parameters.AddWithValue("@k" + i, doc.RootElement.GetProperty("v").GetProperty("id").GetInt64());
                    q.Parameters.AddWithValue("@b" + i, rows[i]);
                }
                if (q.ExecuteNonQuery() != rows.Length) throw new InvalidDataException("Stage");
            }
            Renew();
        });
    }

    internal void Complete(Part p, int rows, int pages, string hash)
    {
        Atomic(() =>
        {
            Lock();
            object[] args = [p.Number, p.Table.Name, p.Low, p.High, rows, pages, hash];
            if (Count("SELECT COUNT(*) FROM ods_part WHERE run_id=@r AND part=@v0", p.Number) == 0)
                Write("INSERT INTO ods_part VALUES(@r,@v0,@v1,@v2,@v3,@v4,@v5,@v6,@e)", args);
            else if (Count("SELECT COUNT(*) FROM ods_part WHERE run_id=@r AND part=@v0 AND obj=@v1 AND lo=@v2 AND hi=@v3 AND n=@v4 AND pages=@v5 AND digest=@v6", args) != 1)
                throw new InvalidDataException("SnapshotDrift");
            Renew();
        });
    }
    internal void Publish(Receipt result, CancellationToken ct)
    {
        using (var setup = Command("SET SESSION group_concat_max_len=64000")) setup.ExecuteNonQuery();
        Atomic(() =>
        {
            Lock(true);
            var digests = new List<string>();
            using (var q = Command("""
                SELECT part,obj,lo,hi,n,pages,digest FROM ods_part WHERE run_id=@r ORDER BY part
                """))
            using (var r = q.ExecuteReader())
                while (r.Read()) digests.Add(Stamp(r.GetInt32(0), r.GetString(1), r.GetInt64(2), r.GetInt64(3), r.GetInt32(4), r.GetInt32(5), r.GetString(6)));
            if (digests.Count != result.Segments || Seal(fingerprint, run, Prior, digests) != result.Digest ||
                Count("SELECT COUNT(*) FROM ods_item WHERE run_id=@r") != result.Rows ||
                Count("SELECT COUNT(*) FROM ods_page WHERE run_id=@r") != result.Pages ||
                Count("SELECT parts FROM ods_run WHERE run_id=@r") != result.Segments)
                throw new InvalidDataException("Incomplete");
            // Independently recompute every page from stored bytes. The primary key spans segments.
            using (var q = Command("""
                SELECT p.part,p.seq,p.cursor_id,p.n,p.digest,count(i.pk),max(i.pk),
                   sha2(group_concat(lower(hex(i.h)) ORDER BY i.pk SEPARATOR ''),256),
                   SUM(o.obj=i.obj AND i.pk BETWEEN o.lo AND o.hi AND i.pk=CAST(json_unquote(json_extract(convert(i.body using utf8mb4),'$.v.id')) AS SIGNED)),
                   p.bytes
                FROM ods_page p JOIN ods_part o ON o.run_id=p.run_id AND o.part=p.part
                LEFT JOIN ods_item i FORCE INDEX(pages) ON i.run_id=p.run_id AND i.part=p.part AND i.seq=p.seq
                WHERE p.run_id=@r GROUP BY p.part,p.seq ORDER BY p.part,p.seq
                """))
            using (var r = q.ExecuteReader())
            {
                var hashes = new List<string>[result.Segments];
                for (int i = 0; i < hashes.Length; i++) hashes[i] = [];
                int total = 0;
                long bytes = 0;
                while (r.Read())
                {
                    ct.ThrowIfCancellationRequested();
                    var page = hashes[r.GetInt32(0) - 1];
                    if (page.Count + 1 != r.GetInt32(1) || r.GetInt32(3) != r.GetInt32(5) || r.GetInt64(2) != r.GetInt64(6)
                       || r.GetString(4) != r.GetString(7) || r.GetInt32(3) != r.GetInt32(8)) throw new InvalidDataException("Integrity");
                    total += r.GetInt32(3);
                    bytes += r.GetInt32(9);
                    page.Add(r.GetString(4));
                }
                if (total != result.Rows || bytes != result.Bytes) throw new InvalidDataException("Count");
                r.Close();
                using var verify = Command("SELECT part,digest FROM ods_part WHERE run_id=@r");
                using var parts = verify.ExecuteReader();
                while (parts.Read())
                    if (parts.GetString(1) != Digests.Combine(hashes[parts.GetInt32(0) - 1])) throw new InvalidDataException("Digest");
            }
            ct.ThrowIfCancellationRequested();
            Write("UPDATE ods_run SET state='Published',finished=utc_timestamp(6),total=@v0,digest=@v1 WHERE " + Live, result.Rows, result.Digest);
            Write("UPDATE ods_control SET published=@r WHERE slot=1 AND published=@v0 AND permit=1 AND stopped=0 AND valid_until>utc_timestamp(6)", Prior);
        });
    }
    internal static string Seal(string config, long run, long prior, IEnumerable<string> parts) =>
        Digests.Hash(FormattableString.Invariant($"{config}/{run}/{prior}/{Digests.Combine(parts)}"));
    internal static string Stamp(int number, string name, long lo, long hi, int n, int pages, string hash) =>
        Digests.Hash(FormattableString.Invariant($"{number}/{name}/{lo}/{hi}/{n}/{pages}/{hash}"));
}
