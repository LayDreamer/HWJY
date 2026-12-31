using System.Globalization;
using System.Text.Json;
using MySqlConnector;
using HWJY.Collector.Core;

namespace Nanda.Segments;

// All source queries share a single InnoDB read view. Never join two snapshots on restart.
internal sealed class Reader(MySqlConnection db, MySqlTransaction tx, Plan plan)
{
    readonly int thread = db.ServerThread;
    MySqlCommand Sql(string sql) => new(sql, db, tx) { CommandTimeout = 30 };

    public void Inspect(Part[] parts)
    {
        if (db.Database != "hwjy_g103_source" || (string?)Sql("SELECT @@server_uuid").ExecuteScalar() != plan.Instance)
            throw new InvalidDataException("Instance");
        foreach (var t in parts.Select(x => x.Table).Distinct())
        {
            // Resolve all names before metadata checks. Identifiers come only from the embedded catalog.
            Sql($"SELECT id FROM `{t.Name}` LIMIT 0").ExecuteScalar();
            using var cmd = Sql("""
                SELECT c.COLUMN_NAME,c.COLUMN_TYPE,c.IS_NULLABLE,IFNULL(c.COLLATION_NAME,''),c.COLUMN_KEY
                FROM information_schema.COLUMNS c JOIN information_schema.TABLES t
                ON c.TABLE_SCHEMA=t.TABLE_SCHEMA AND c.TABLE_NAME=t.TABLE_NAME
                WHERE c.TABLE_SCHEMA=DATABASE() AND BINARY c.TABLE_NAME=BINARY @name AND t.ENGINE='InnoDB'
                """);
            cmd.Parameters.AddWithValue("@name", t.Name);
            using var r = cmd.ExecuteReader();
            int pk = 0, seen = 0;
            while (r.Read())
            {
                var f = r.GetString(0);
                if (r.GetString(4) == "PRI") { pk++; if (f != "id") throw new InvalidDataException("Primary"); }
                if (!t.Columns!.TryGetValue(f, out var spec) || f == "roster") continue;
                if (!spec.SequenceEqual(new[] { r.GetString(1), r.GetString(2), r.GetString(3) }))
                    throw new InvalidDataException("Schema");
                seen++;
            }
            if (pk != 1 || seen != t.Fields.Count(f => f != "roster")) throw new InvalidDataException("Schema");
        }
    }

    public IEnumerable<Slice> Read(Part p, CancellationToken ct)
    {
        // Keep optimizer estimates inside the existing cap even on dense secondary-key domains.
        if (p.Keys != null || p.High - p.Low < 2500)
        {
            foreach (var s in Window(p, ct)) yield return s;
            yield break;
        }
        int seq = 0;
        for (long cursor = p.Low; cursor <= p.High; cursor += 2500)
        {
            var window = p with { Low = cursor, High = Math.Min(cursor + 2499, p.High) };
            foreach (var s in Window(window, ct)) yield return s with { Page = ++seq };
        }
    }

    IEnumerable<Slice> Window(Part p, CancellationToken ct)
    {
        var t = p.Table;
        string from = $" FROM `{t.Name}` t FORCE INDEX(PRIMARY) ";
        from += t.Scope switch
        {
            "task" => "STRAIGHT_JOIN PTask u ON u.id=t.ptask_id WHERE u.company_id=@co",
            "roster" => "WHERE 1=1",
            "company_id" or "companyID" or "id" => $"WHERE t.`{t.Scope}`=@co",
            _ => throw new InvalidDataException("Scope")
        };
        if (t.Name == "User")
            from += " AND EXISTS(SELECT 1 FROM Sheet s WHERE s.company_id=@co AND s.user_id=t.id)";
        if (p.Keys != null) from += " AND t.id IN (" + string.Join(',', p.Keys) + ")";
        from += " AND t.id>@last AND t.id<=@hi ORDER BY t.id LIMIT ";
        long last = p.Low - 1;
        MySqlCommand Query(string sql)
        {
            var q = Sql(sql);
            q.Parameters.AddWithValue("@co", plan.Company);
            q.Parameters.AddWithValue("@last", last);
            q.Parameters.AddWithValue("@hi", p.High);
            return q;
        }

        var projection = string.Join(',', t.Fields.Select(f => f == "roster" ? "@co AS roster" : $"t.`{f}`"));
        var pageSql = "SELECT " + projection + from + plan.Limits.Page;
        var countSql = "SELECT t.id" + from + (plan.Limits.Width + 1);
        foreach (var statement in new[] { countSql, pageSql })
        {
            using var explain = Query("EXPLAIN " + statement);
            using var r = explain.ExecuteReader();
            long cost = 1;
            while (r.Read())
            {
                var extra = r["Extra"].ToString()!;
                if (r["table"] is DBNull && (extra.Contains("Impossible") || extra.Contains("no matching", StringComparison.OrdinalIgnoreCase))) continue;
                if (r["rows"] is DBNull) throw new InvalidDataException("UnknownPlan");
                long rows = Math.Max(1, Convert.ToInt64(r["rows"]));
                cost = checked(cost * rows);
                if (cost > t.Limits.Rows * 2L + 64 || (r["type"].ToString() is "ALL" or "index" && rows > 64) ||
                    (cost > 512 && (extra.Contains("filesort") || extra.Contains("temporary"))))
                    throw new InvalidDataException($"PlanBudget.{t.Name}.{cost}.{rows}.{r["type"]}");
            }
        }
        using var count = Query("SELECT COUNT(*) FROM (" + countSql + ") bounded");
        int expected = Convert.ToInt32(count.ExecuteScalar());
        if (expected > plan.Limits.Width) throw new InvalidDataException("Width");
        var types = t.Fields.ToDictionary(f => f, f => t.Columns![f][0]);
        int seen = 0, page = 0;
        while (seen < expected)
        {
            ct.ThrowIfCancellationRequested();
            List<string> rows = [];
            using (var q = Query(pageSql))
            using (var r = q.ExecuteReader())
            {
                while (r.Read())
                {
                    var id = Convert.ToInt64(r["id"]);
                    if (id <= last || id > p.High) throw new InvalidDataException("KeyOrder");
                    last = id;
                    var values = new Dictionary<string, object?>();
                    foreach (var f in t.Fields)
                        values[f] = r[f] switch
                        {
                            DBNull => null,
                            float n => n.ToString("R", CultureInfo.InvariantCulture),
                            DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                            var v => v
                        };
                    rows.Add(JsonSerializer.Serialize(new { t = types, v = values }));
                }
            }
            if (rows.Count == 0 || (seen += rows.Count) > expected) throw new InvalidDataException("Count");
            yield return new(p.Number, ++page, last, new(rows.ToArray()));
        }
        if (db.ServerThread != thread || tx.Connection != db) throw new InvalidDataException("Snapshot");
    }
}
