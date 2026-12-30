using System.Data;
using System.Diagnostics;
using System.Reflection;
using FreeSql;
using Hwjy.Messaging;
using Hwjy.Messaging.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using ZhonTai.Admin.Core.Db;

internal static partial class Lab
{
    static string Env(string key) => Environment.GetEnvironmentVariable("G2_" + key) ?? throw new InvalidOperationException(key);
    static string Connection = null!;
    static IFreeSql Db = null!;
    static readonly MessagingOptions Options = new() { LeaseMs = 1800, RenewMs = 400, BatchSize = 32, Parallelism = 4,
        IdleMs = 40, MaxRetries = 2, BackoffMs = 300, MaxBackoffMs = 900 };
    static MessageStore Store => new(Db, Options);
    static string Mode = "";
    static void Check(bool ok, string reason) { if (!ok) throw new InvalidOperationException(reason); }
    static void Report(string name, string data) => Console.WriteLine($"{DateTime.UtcNow:O} {name} PASS {data}");

    static string Verify(string user, string secret)
    {
        var port = uint.Parse(Env("PORT"));
        Check(port is >= 34306 and <= 34379 && Guid.TryParse(Env("UUID"), out _), "target");
        var cs = new MySqlConnectionStringBuilder
        {
            Server = "127.0.0.1", Port = port, Database = "hwjy_g2_test", UserID = user,
            Password = Env(secret), SslMode = MySqlSslMode.Required, ConnectionTimeout = 5,
            AllowUserVariables = true
        }.ConnectionString;
        using var c = new MySqlConnection(cs);
        c.Open();
        using var cmd = new MySqlCommand("""
            SELECT CONCAT_WS('|',@@port,@@server_uuid,@@datadir, database(),current_user(),version())
            FROM g2_test_identity WHERE instance_uuid=@@server_uuid AND port=@@port AND marker=@marker
            """, c);
        cmd.Parameters.AddWithValue("@marker", Env("MARKER"));
        Check((string?)cmd.ExecuteScalar() == $"{port}|{Env("UUID")}|/var/lib/mysql/|hwjy_g2_test|{user}@%|8.4.11", "wrong instance");
        return cs;
    }

    static string Sql(string sql, params object[] args)
    {
        using var c = new MySqlConnection(Connection);
        c.Open();
        using var cmd = new MySqlCommand(sql, c);
        for (int i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue("@p" + i, args[i]);
        return Convert.ToString(cmd.ExecuteScalar()) ?? "";
    }

    static int Count(string table, string where = "true") => int.Parse(Sql($"SELECT COUNT(*) FROM {table} WHERE {where}"));
    static string Row(string id) => $"event_id='{id}'";
    static string Status(string id) => Sql("SELECT status FROM pub_outbox WHERE event_id=@p0", id);
    static int Results(string id) => Count("g2_test_ledger", Row(id) + " AND kind<>'source'");
    static string Triple(string id) => $"{Count("g2_test_order", $"id='{id}'")}/{Count("g2_test_ledger", Row(id))}/{Count("pub_outbox", Row(id))}";
    static void Signal(string id) => Sql("INSERT INTO g2_test_sync VALUES(@p0,1) ON DUPLICATE KEY UPDATE n=n+1", id);
    static bool Signaled(string id) => Sql("SELECT n FROM g2_test_sync WHERE k=@p0", id) != "";
    static async Task Until(Func<bool> test, string stage, int seconds = 35)
    {
        var time = Stopwatch.StartNew();
        while (!test())
        {
            Check(time.Elapsed.TotalSeconds < seconds, "timeout " + stage);
            await Task.Delay(25);
        }
    }

    static void Migrate()
    {
        Connection = Verify("g2_migrate", "MIGRATE");
        string root = Path.GetFullPath("database/mysql"), manifest = Path.Combine(root, "g2-main.json");
        var executor = new P0MigrationExecutor(Connection, root);
        const string version = "20261227.201";
        using (var log = new MySqlConnection(new MySqlConnectionStringBuilder(Connection) { Database = "hwjy_g2_log_test" }.ConnectionString))
        {
            log.Open();
            using var identity = new MySqlCommand("SELECT CONCAT_WS('|',@@server_uuid,@@port,database())", log);
            Check((string?)identity.ExecuteScalar() == $"{Env("UUID")}|{Env("PORT")}|hwjy_g2_log_test", "log target");
            var executorLog = new P0MigrationExecutor(new MySqlConnectionStringBuilder(Connection) { Database = "hwjy_g2_log_test" }.ConnectionString, root);
            executorLog.Apply(Path.Combine(root, "dev-log.json"), "g2");
            executorLog.Verify(Path.Combine(root, "dev-log.json"));
        }
        int Tables() => Count("information_schema.tables", "table_schema=database()");
        Check(Tables() == 1, "not empty");
        executor.Apply(Path.Combine(root, "dev-main.json"), "g2");
        int baseline = Tables();
        Check(executor.Apply(manifest, "g2").AppliedVersions.Single() == version && Tables() == baseline + 2, "apply");
        Check(executor.Apply(manifest, "g2").AlreadyApplied, "repeat");
        executor.Verify(manifest);
        // Prove DML before rollback without erasing any committed record.
        using (var unit = Db.CreateUnitOfWork())
        {
            unit.GetOrBeginTransaction();
            Store.Append(unit, Envelope("migration"), "A");
            unit.Rollback();
        }
        Check(Count("pub_outbox") == 0, "probe rollback");
        executor.Rollback(manifest, version, "g2");
        Check(Tables() == baseline && Sql("select Status from p0_schema_migration where version=@p0", version) == "RolledBack", "rollback");
        executor.Recover(manifest, version, "g2");
        executor.Verify(manifest);
        Check(Tables() == baseline + 2, "recover");
        var indexes = Sql("SELECT GROUP_CONCAT(DISTINCT index_name ORDER BY index_name) FROM information_schema.statistics WHERE table_schema=database() AND table_name IN ('pub_outbox','pub_inbox')");
        foreach (var name in new[] { "ux_delivery", "ux_receipt", "ix_due", "ix_review", "ix_aggregate", "ux_event_anchor", "ux_request" })
            Check(indexes.Contains(name), name);
        Sql(File.ReadAllText("tools/Hwjy.G2/fixtures.sql"));
        Report("T16", $"MySQL={Sql("select version()")} baseline+identity={baseline} apply={baseline+2} repeat=0 down={baseline} recover={baseline+2} {indexes}");

    }

    static Message Envelope(string id, int version = 1) => new(id, "test", version, "aggregate-" + id, id, "{\"qty\":7}", "trace-" + id);

    static void Publish(string id, string keys = "A", int fault = 0, int version = 1, bool observe = false)
    {
        using var unit = Db.CreateUnitOfWork();
        unit.IsolationLevel = IsolationLevel.ReadCommitted;
        var tx = unit.GetOrBeginTransaction();
        try
        {
            Db.Ado.ExecuteNonQuery(tx, "INSERT INTO g2_test_order VALUES(@id,7,'posted',CONNECTION_ID())", new { id });
            if (fault == 1) throw new Injected();
            Db.Ado.ExecuteNonQuery(tx, "INSERT INTO g2_test_ledger VALUES(@id,'source',7,CONNECTION_ID())", new { id });
            if (fault == 2) throw new Injected();
            Store.Append(unit, Envelope(id, version), keys.Split(','));
            if (fault == 3) throw new Injected();
            if (observe)
            {
                Check(ReferenceEquals(tx, unit.GetOrBeginTransaction(false)), "transaction changed");
                Check(Triple(id) == "0/0/0", "uncommitted visible");
                Check(unit.Orm.Ado.QuerySingle<int>( "SELECT count(*) FROM pub_outbox WHERE event_id=@id", new { id }) == 1, "transaction cannot read own writes");
            }
            unit.Commit();
        }
        catch (Injected) { unit.Rollback(); }
    }

    sealed class Injected : Exception;

    static async Task<int> Main(string[] args)
    {
        try
        {
            Mode = args[0];
            var runtime = Verify("g2_app", "APP");
            using var db = new FreeSqlBuilder().UseConnectionString(DataType.MySql, runtime)
                .UseAutoSyncStructure(false).Build();
            Db = db;
            // Separate pool prevents the observer reusing the producer session after commit.
            Connection = new MySqlConnectionStringBuilder(runtime) { ApplicationName = "g2-observer" }.ConnectionString;
            if (Mode == "migrate") Migrate();
            else if (Mode == "host") await HostProbe();
            else if (Mode == "suite") await Suite();
            else if (Mode == "producer")
            {
                Publish(args[1]);
                Signal(args[1]);
                await Task.Delay(Timeout.Infinite);
            }
            else await HostProcess(args[1]);
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"FAIL {Mode} {e.GetType().Name} " +
                (e is MySqlException mysql ? mysql.Number : e is InvalidOperationException ? e.Message.Split(';')[0] : "") +
                Environment.NewLine + e.StackTrace);
            return 1;
        }
    }
}
