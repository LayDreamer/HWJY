using System.Data;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using HWJY.Collector.Core;
using MySqlConnector;

namespace HWJY.Collector.Nanda;

public record CaptureInput(ApprovedKeys Keys,Window? Range,int Revision,string? Challenge=null);
public record Window(string Table,long First,long Last,string[] Before,string[] After);
public record Column(string Name, string Type, string Nullable, string Collation, string Key);

public sealed class NandaSnapshot : ISnapshot
{
    private readonly MySqlConnection db;
    private readonly MySqlTransaction tx;
    private readonly SourceProfile source;
    private readonly Dictionary<string, Dictionary<string, string>> schemas = new();
    private readonly int thread;
    private Window? range;
    private IReadRoster? roster;
    private readonly Dictionary<long,long[][]> chunks=new();
    private int part;
    private readonly HashSet<long> primaryOrder=[];
    public List<ProbeRow> Checks {get;}=[];
    public Dictionary<string,string> Plans {get;}=new();
    private NandaSnapshot(MySqlConnection db, MySqlTransaction tx, SourceProfile source)
    {
        this.db = db; this.tx = tx; this.source = source; thread = db.ServerThread;
    }

    public static async Task<ISnapshot> Open(MySqlConnection db, SourceProfile source, CancellationToken ct, IReadRoster? authorization=null,Window? window=null)
    {
        try
        {
            if (db.Database != source.Database || source.Strategy != "ConsistentKeyset" || source.Page is < 1 or > 500 ||
                source.Timeout is < 1 or > 30 || source.Retries is < 0 or > 4) throw new InvalidDataException("G1.Strategy");
            var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead, true, ct);
            var reader = new NandaSnapshot(db, tx, source) { roster=authorization,range=window };
            // Pin metadata for every input on this connection before consuming any pages.
            foreach (var table in source.Objects)
            {
                if(NeedsKeys(table))
                {
                    var keys=authorization?.Allowed(source,table)??throw new InvalidDataException("G1.Scope");
                    if(keys.Length is 0 or >100000 || keys.Any(k=>k<=0) || keys.Distinct().Count()!=keys.Length)
                        throw new InvalidDataException("G1.Scope");
                    reader.chunks.Add(table.Id,keys.Order().Chunk(32).ToArray());
                }
                await using var check = reader.Sql("SELECT COUNT(*) " + reader.From(table) + " AND 1=0");
                check.Parameters.AddWithValue("@company", source.Company);
                await check.ExecuteScalarAsync(ct);
            }
            return reader;
        }
        catch { await db.DisposeAsync(); throw; }
    }
    private MySqlCommand Sql(string sql) => new(sql, db, tx) { CommandTimeout = source.Timeout };
    private static string Q(string value) =>
        value.Length > 0 && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? $"`{value}`" : throw new InvalidDataException("G1.Identifier");

    private string From(ObjectProfile table)
    {
        // PK is validated as a MySQL INT. Include the whole signed and unsigned domain,
        // even on page one, so the optimizer can consider a range access path.
        var predicate=Authorized(table)+(table.Columns!=null?" AND t.id>=-2147483648":"");
        if(range is not { } w || w.Table!=table.Name) return predicate;
        if(w.First<=0 || w.Last<w.First || table.Budget!=null) throw new InvalidDataException("G1.Range");
        return predicate+$" AND t.id BETWEEN {w.First} AND {w.Last}";
    }
    private static bool NeedsKeys(ObjectProfile t)=>t.Scope is "mock_scope" or "roster" || t.Name=="User" && t.Columns!=null;
    private int Parts(ObjectProfile table)=>chunks.TryGetValue(table.Id,out var keys)?keys.Length:1;
    private string Authorized(ObjectProfile table)
    {
        if (!source.Objects.Contains(table)) throw new InvalidDataException("G1.Object");
        var sql = $" FROM {Q(table.Name)} t ";
        if(primaryOrder.Contains(table.Id)) sql+="FORCE INDEX (PRIMARY) ";
        if (NeedsKeys(table))
        {
            var ids=chunks[table.Id][part];
            if (ids.Length is 0 or >512 || ids.Any(i=>i<=0)) throw new InvalidDataException("G1.Scope");
            var where=sql+$"WHERE t.id IN ({string.Join(',',ids)})";
            if (table.Name=="User")
                return where+" AND t.company_id=@company AND EXISTS(SELECT 1 FROM Sheet h WHERE h.company_id=@company AND h.user_id=t.id)";
            return where+(roster!.PhysicalScope(source) ? " AND t.mock_scope=@company" : "");
        }
        return table.Scope == "task" ?
            sql + (primaryOrder.Contains(table.Id)?"STRAIGHT_JOIN ":"JOIN ") + "`PTask` p ON p.`id`=t.`ptask_id` WHERE p.`company_id`=@company" :
            sql + $"WHERE t.{Q(table.Scope)}=@company";
    }

    private bool Virtual(ObjectProfile table,string key) =>
        (table.Scope is "mock_scope" or "roster") && key==table.Scope && !roster!.PhysicalScope(source);

    private string Fields(ObjectProfile table) => string.Join(",",table.Fields.Select(f=>
        Virtual(table,f) ? "@company AS "+Q(f) : "t."+Q(f)));

    private string CountSql(ObjectProfile t)=> "SELECT t.id "+From(t)+" ORDER BY t.id LIMIT "+(t.Limits.Rows+1);
    private string PageSql(ObjectProfile t,bool cursor)=>"SELECT "+Fields(t)+From(t)+
        (cursor?" AND t.id>@last":"")+" ORDER BY t.id LIMIT @page";
    private async Task CheckPlan(ObjectProfile table,CancellationToken ct)
    {
        await using var index=Sql("""
            SELECT INDEX_NAME,GROUP_CONCAT(COLUMN_NAME ORDER BY SEQ_IN_INDEX)
            FROM information_schema.STATISTICS WHERE TABLE_SCHEMA=DATABASE() AND BINARY TABLE_NAME=BINARY @table
             AND INDEX_TYPE='BTREE' GROUP BY INDEX_NAME HAVING SUM(SUB_PART IS NOT NULL)=0
            """);
        index.Parameters.AddWithValue("@table",table.Name);
        Dictionary<string,string> indexes=[];
        await using(var r=await index.ExecuteReaderAsync(ct))
            while(await r.ReadAsync(ct)) indexes.Add(r.GetString(0),r.GetString(1));
        if(indexes.GetValueOrDefault("PRIMARY")!="id" || table.Pk!="id") throw new InvalidDataException("G1.Primary");
        var prefix=table.Scope=="task"?"ptask_id":table.Scope;
        var capability=NeedsKeys(table)?"roster":prefix=="id"?"primary":
            indexes.Values.Any(v=>(v+",").StartsWith(prefix+",id,",StringComparison.Ordinal))?"composite":
            indexes.ContainsValue(prefix)?"extended":"cursor";
        long worst=0;
        var keys=new SortedSet<string>();
        bool limited=capability=="cursor";
        async Task Explain(string statement,long? cursor)
        {
            await using var plan=Sql("EXPLAIN "+statement);
            plan.Parameters.AddWithValue("@company",source.Company);
            plan.Parameters.AddWithValue("@last",cursor);
            plan.Parameters.AddWithValue("@page",source.Page);
            await using var rows=await plan.ExecuteReaderAsync(ct);
            long cost=1;
            bool seen=false,sort=false;
            while(await rows.ReadAsync(ct))
            {
                seen=true;
                var extra=rows["Extra"].ToString()!;
                if(rows["table"] is DBNull && (extra.Contains("Impossible") || extra.Contains("no matching") || extra.Contains("No matching"))) continue;
                if(rows["rows"] is DBNull) throw new InvalidDataException("G1.UnknownPlan."+table.Name);
                long estimate=Math.Max(1,Convert.ToInt64(rows["rows"]));
                cost=checked(cost*estimate);
                sort|=extra.Contains("filesort") || extra.Contains("temporary");
                var scan=rows["type"].ToString() is "ALL" or "index";
                limited|=scan || sort;
                keys.Add(rows["type"]+"/"+(rows["key"] is DBNull?"-":rows["key"]));
                if(cost>table.Limits.Rows*2L+64 || scan && estimate>64 || sort && cost>512)
                    throw new InvalidDataException("G1.PlanBudget."+table.Name);
            }
            if(!seen) throw new InvalidDataException("G1.UnknownPlan."+table.Name);
            worst=Math.Max(worst,cost);
        }
        for(part=0;part<Parts(table);part++)
        {
            await Explain(CountSql(table),null);
            await Explain(PageSql(table,false),null);
            var start=range?.Table==table.Name?range.First:0;
            await Explain(PageSql(table,true),start);
            await Explain(PageSql(table,true),range?.Table==table.Name?range.Last:2147483646);
        }
        part=0;
        Plans[table.Name]=$"{(limited?"Restricted":"Compatible")} {capability} {string.Join(',',keys)} max={worst} cap={table.Limits.Rows*2L+64} chunks={Parts(table)}";
    }
    public async Task<(string Schema, int Count)> Inspect(ObjectProfile table, CancellationToken ct)
    {
        await using var cmd = Sql("""
            SELECT c.COLUMN_NAME,c.COLUMN_TYPE,c.IS_NULLABLE,COALESCE(c.COLLATION_NAME,''),c.COLUMN_KEY
            FROM information_schema.COLUMNS c JOIN information_schema.TABLES t
             ON t.TABLE_SCHEMA=c.TABLE_SCHEMA AND t.TABLE_NAME=c.TABLE_NAME
            WHERE c.TABLE_SCHEMA=DATABASE() AND BINARY c.TABLE_NAME=BINARY @name AND t.ENGINE='InnoDB'
            ORDER BY c.ORDINAL_POSITION
            """);
        cmd.Parameters.AddWithValue("@name", table.Name);
        List<Column> columns = [];
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) columns.Add(new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4)));
        if (table.Columns!=null)
        {
            var expected=table.Columns;
            foreach(var (name,spec) in expected)
            {
                if(Virtual(table,name)) { columns.Add(new(name,spec[0],spec[1],spec[2],"")); continue; }
                if(columns.SingleOrDefault(c=>c.Name==name) is not { } col ||
                    !spec.SequenceEqual(new[]{col.Type,col.Nullable,col.Collation}))
                    throw new InvalidDataException("G1.Schema."+table.Name);
            }
            if (table.Fields.Any(f=>!expected.ContainsKey(f))) throw new InvalidDataException("G1.Schema");
            try { await CheckPlan(table,ct); }
            catch(InvalidDataException e) when(e.Message=="G1.PlanBudget."+table.Name &&
                table.Name is "StockDetail" or "CodeRelation" or "SheetDetail" or "SailsScanLog")
            {
                // A secondary range can require a full filesort. Retry only on a validated id PK,
                // rerunning every EXPLAIN under the same budgets before count or data access.
                part=0;
                primaryOrder.Add(table.Id);
                await CheckPlan(table,ct);
                Plans[table.Name]+=" forced=PRIMARY";
            }
        }
        var types = table.Fields.ToDictionary(f => f, f => columns.Single(x => x.Name == f).Type);
        if (columns.Single(x => x.Key == "PRI").Name != table.Pk || !types[table.Pk].StartsWith("int(", StringComparison.Ordinal)
            || types.Values.Any(x => !(x is "datetime" or "float" || x.StartsWith("int(") || x.StartsWith("tinyint(") || x.StartsWith("varchar("))))
            throw new InvalidDataException("G1.Schema");
        if (table.Columns!=null)
            columns=table.Fields.Select(f=>columns.Single(c=>c.Name==f) with { Key=f==table.Pk?"PRI":"" }).ToList();
        schemas[table.Name] = types;
        int total=0;
        for(part=0;part<Parts(table);part++)
        {
            await using var count=Sql("SELECT COUNT(*) FROM ("+CountSql(table)+") bounded");
            count.Parameters.AddWithValue("@company",source.Company);
            total=checked(total+Convert.ToInt32(await count.ExecuteScalarAsync(ct)));
            if(total>table.Limits.Rows) break;
        }
        part=0;
        var outside=range!=null && range.Table==table.Name ? range.Before.Length+range.After.Length : 0;
        var digest=Digests.Hash(JsonSerializer.Serialize(columns));
        var countRows=checked(total+outside);
        if(table.Columns!=null) Checks.Add(new(table.Id,digest,countRows,Plans[table.Name]));
        return (digest,countRows);
    }

    public string Configuration(ObjectProfile table) => Configuration(source,table,schemas[table.Name]);

    // Center builds the ODS validation contract itself. No SQL or JSON schema from a peer.
    public static string Configuration(SourceProfile source,ObjectProfile table,Dictionary<string,string>? types=null)
    {
        types ??= table.Fields.ToDictionary(f=>f,f=>table.Columns![f][0]);
        var properties = types.ToDictionary(x => x.Key, x =>
        {
            var kind = x.Value.Contains("int(") ? "integer" : "string";
            return new { type = x.Key == table.Pk || table.Columns?[x.Key][1] == "NO" ? new[] { kind } : new[] { kind, "null" } };
        });
        var config = JsonSerializer.SerializeToNode(new
        {
            @ref = source.Fingerprint,
            contract = JsonSerializer.Serialize(source),
            schema = table.Columns,
            pk = table.Pk,
            scope = table.Scope,
            time = table.Time,
            rowLimit = table.Limits.Rows,
            page = source.Page,
            keyType = types[table.Pk],
            types,
            strategy = source.Strategy,
            fields = table.Fields,
            validation = new
            {
                type = "object",
                required = new[] { "t", "v" },
                additionalProperties = false,
                properties = new { t = new { type = "object" }, v = new { type = "object", required = table.Fields, additionalProperties = false, properties } }
            }
        })!.AsObject();
        if (table.Columns == null) { config.Remove("contract"); config.Remove("schema"); config.Remove("rowLimit"); }
        return config.ToJsonString();
    }

    public async IAsyncEnumerable<Batch> Read(ObjectProfile table, [EnumeratorCancellation] CancellationToken ct)
    {
        if(range is { } window && window.Table==table.Name)
        {
            var buffer=new List<string>(window.Before);
            await foreach(var page in Pages(table,ct)) buffer.AddRange(page.Rows);
            buffer.AddRange(window.After);
            if(buffer.Count>table.Limits.Rows) throw new InvalidDataException("G1.Range");
            foreach(var batch in buffer.Chunk(source.Page)) yield return new(batch);
            yield break;
        }
        await foreach(var page in Pages(table,ct)) yield return page;
    }
    private async IAsyncEnumerable<Batch> Pages(ObjectProfile table,[EnumeratorCancellation] CancellationToken ct)
    {
        long? last=null;
        List<string> buffer=[];
        for(part=0;part<Parts(table);part++)
        while (true)
        {
            await using var cmd=Sql(PageSql(table,last.HasValue));
            cmd.Parameters.AddWithValue("@company", source.Company);
            cmd.Parameters.AddWithValue("@page", source.Page);
            if (last.HasValue) cmd.Parameters.AddWithValue("@last", last.Value);
            List<string> rows = [];
            await using (var reader = await cmd.ExecuteReaderAsync(ct))
            {
                while (await reader.ReadAsync(ct))
                {
                    long key = Convert.ToInt64(reader[table.Pk]);
                    if (last.HasValue && key <= last.Value) throw new InvalidDataException("G1.KeyOrder");
                    last = key;
                    var values = new Dictionary<string, object?>();
                    foreach (var field in table.Fields)
                        values[field] = reader[field] switch
                        {
                            DBNull => null,
                            float f => f.ToString("R", CultureInfo.InvariantCulture),
                            DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                            var v => v
                        };
                    rows.Add(JsonSerializer.Serialize(new { t = schemas[table.Name], v = values }));
                }
            }
            foreach(var row in rows)
            {
                buffer.Add(row);
                if(buffer.Count==source.Page){ yield return new(buffer.ToArray()); buffer.Clear(); }
            }
            if (rows.Count < source.Page) break;
        }
        part=0;
        if(buffer.Count>0) yield return new(buffer.ToArray());
    }
    public async Task Verify(CancellationToken ct)
    {
        await using var cmd = Sql("SELECT CONNECTION_ID()");
        if (db.ServerThread != thread || Convert.ToInt64(await cmd.ExecuteScalarAsync(ct)) != thread || tx.Connection != db)
            throw new InvalidDataException("G1.Snapshot");
    }
    public async ValueTask DisposeAsync()
    {
        try { await tx.DisposeAsync(); } finally { await db.DisposeAsync(); }
    }
}
