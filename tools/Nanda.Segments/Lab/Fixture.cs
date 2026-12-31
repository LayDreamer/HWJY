using MySqlConnector;
using Nanda.Segments;
using System.Reflection;
using System.Diagnostics;
using System.Text.Json;
using HWJY.Collector.Core;
using HWJY.Collector.Nanda;

internal static partial class Lab
{
    static string Env(string key) => Environment.GetEnvironmentVariable("G103_" + key) ?? throw new InvalidOperationException("Missing");
    static MySqlConnection Open(bool source, bool admin = false, bool init = false)
    {
        string prefix = source ? "SRC" : "ODS";
        var cfg = new MySqlConnectionStringBuilder
        {
            Server = "127.0.0.1",
            Port = uint.Parse(Env(prefix)),
            UserID = admin ? "root" : source ? "nd_read" : "nd_stage",
            Password = Env(prefix + (admin ? "_ROOT" : "_APP")),
            Database = init ? "" : source ? "hwjy_g103_source" : "hwjy_g103_ods",
            Pooling = false,
            ConnectionTimeout = 5,
            DefaultCommandTimeout = 120,
            TreatTinyAsBoolean = false,
            SslMode = MySqlSslMode.Required
        };
        var db = new MySqlConnection(cfg.ConnectionString);
        db.Open();
        if (!db.ServerVersion.StartsWith(source ? "5.7.44" : "8.4.11") || S(db, "SELECT @@hostname") != Env(prefix + "_HOST"))
            throw new InvalidDataException("Identity");
        return db;
    }
    static string S(MySqlConnection db, string sql)
    {
        using var c = db.CreateCommand();
        c.CommandText = sql;
        return Convert.ToString(c.ExecuteScalar()) ?? "";
    }
    static void Exec(MySqlConnection db, string sql)
    {
        using var c = db.CreateCommand();
        c.CommandText = sql;
        c.ExecuteNonQuery();
    }
    static string Load(string name)
    {
        using var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Lab." + name + ".sql")!);
        return r.ReadToEnd();
    }
    static void Install()
    {
        using var src = Open(true, true, true);
        using var ods = Open(false, true, true);
        Exec(src, Load("history").Replace("hwjy_nd_history", "hwjy_g103_source"));
        Exec(ods, "CREATE DATABASE hwjy_g103_ods CHARACTER SET utf8mb4 COLLATE utf8mb4_bin;USE hwjy_g103_ods;" + Load("candidate"));
        string read = Env("SRC_APP"), stage = Env("ODS_APP");
        if (!Guid.TryParseExact(read, "N", out _) || !Guid.TryParseExact(stage, "N", out _)) throw new InvalidDataException("Fixture");
        Exec(src, $"CREATE USER 'nd_read'@'%' IDENTIFIED BY '{read}' REQUIRE SSL;");
        foreach (var t in Plan.Catalog())
            Exec(src, $"GRANT SELECT ON hwjy_g103_source.`{t.Name}` TO 'nd_read'@'%'");
        Exec(ods, $"""
            CREATE USER 'nd_stage'@'%' IDENTIFIED BY '{stage}' REQUIRE SSL;
            GRANT SELECT, UPDATE(published) ON hwjy_g103_ods.ods_control TO 'nd_stage'@'%';
            GRANT SELECT,INSERT,UPDATE ON hwjy_g103_ods.ods_run TO 'nd_stage'@'%';
            GRANT SELECT,INSERT ON hwjy_g103_ods.ods_item TO 'nd_stage'@'%';
            GRANT SELECT,INSERT ON hwjy_g103_ods.ods_part TO 'nd_stage'@'%';
            GRANT SELECT,INSERT ON hwjy_g103_ods.ods_page TO 'nd_stage'@'%';
            """);
        Console.WriteLine($"source={src.ServerVersion} ods={ods.ServerVersion} tls=Required");
    }
    static readonly Dictionary<string, int> Large = new()
    {
        ["StockDetail"] = 300000,
        ["CodeRelation"] = 100000,
        ["SheetDetail"] = 10001,
        ["Stock"] = 10000,
        ["SheetItem"] = 9999,
        ["Winner"] = 1025
    };
    static Plan Profile(MySqlConnection db, bool big = false)
    {
        var scope = Plan.Catalog().ToDictionary(t => t.Name, t => t.Name == "Company" ? new Domain(1, 1) :
            new Domain(1, big ? Large.GetValueOrDefault(t.Name, 20) : t.Name == "SheetDetail" ? 10003 : 20,
                       t.Scope == "roster" || t.Name == "User" ? [1] : null));
        return new(S(db, "SELECT @@server_uuid"), 1, 1, 1, 1, scope, new Limits(Lease: big ? 120 : 8));
    }
    static void Authorize(MySqlConnection ods, Plan p)
    {
        Exec(ods, $"""
            INSERT INTO ods_control(slot,boundary,config,valid_until,permit)
            VALUES(1,'{p.Boundary}','{p.Fingerprint}',timestampadd(hour,1,utc_timestamp(6)),1)
            ON DUPLICATE KEY UPDATE config='{p.Fingerprint}',boundary='{p.Boundary}'
            """);
    }
    static void Seed(MySqlConnection db)
    {
        foreach (var t in Plan.Catalog())
        {
            var fields = new List<string>();
            var values = new List<string>();
            using (var c = new MySqlCommand($"SHOW COLUMNS FROM `{t.Name}`", db))
            using (var r = c.ExecuteReader())
                while (r.Read())
                {
                    string f = r.GetString(0), type = r.GetString(1);
                    fields.Add($"`{f}`");
                    values.Add(type == "json" ? "NULL" : type.StartsWith("varchar") ? "'S1'" : type.StartsWith("datetime") ? "'2026-01-01 00:00:00'" :
                        f is "delete" or "del_flag" ? "0" : "1");
                }
            Exec(db, $"INSERT INTO `{t.Name}` ({string.Join(',', fields)}) VALUES ({string.Join(',', values)})");
        }
        Exec(db, """
            INSERT INTO SheetDetail(id,company_id) VALUES(10003,2);
            INSERT INTO PTask(id,company_id) VALUES(2,2);
            INSERT INTO CodeRelation(id,ptask_id) VALUES(2,2);
            INSERT INTO User(id,company_id,`delete`) VALUES(2,1,0);
            INSERT INTO wx_mch_pay_log(id) VALUES(2);
            """);
    }
    static void Expand(MySqlConnection db)
    {
        Exec(db, "CREATE TEMPORARY TABLE seq(i int PRIMARY KEY);INSERT INTO seq VALUES(1)");
        for (int i = 1; i < 300000; i *= 2)
        {
            Exec(db, $"CREATE TEMPORARY TABLE copy_seq AS SELECT i+{i} AS i FROM seq WHERE i+{i}<=300000;INSERT INTO seq SELECT i FROM copy_seq;DROP TEMPORARY TABLE copy_seq");
        }
        Exec(db, "DELETE FROM CodeRelation WHERE id=2");
        foreach (var (name, n) in Large)
        {
            var t = Plan.Catalog().Single(t => t.Name == name);
            string fields = string.Join(',', t.Fields.Select(f => $"`{f}`"));
            string values = string.Join(',', t.Fields.Select(f => f == "id" ? "i" : f == "code" ? "concat('S',i)" : $"b.`{f}`"));
            Exec(db, $"INSERT INTO `{name}` ({fields}) SELECT {values} FROM seq JOIN `{name}` b ON b.id=1 WHERE i BETWEEN 2 AND {n}");
            Exec(db, $"ANALYZE TABLE `{name}`");
        }
    }
    static async Task Parity(Plan p, MySqlConnection ods)
    {
        var tables = Plan.Catalog();
        var profile = p.Profile(tables);
        var grant = new ApprovedKeys(profile.Alias, profile.Instance, profile.Company, profile.Database,
            tables.Where(t => p.Scope[t.Name].Keys != null).ToDictionary(t => t.Id, t => p.Scope[t.Name].Keys!));
        await using var reference = await NandaSnapshot.Open(Open(true), profile, default, grant);
        foreach (var t in tables)
        {
            var info = await reference.Inspect(t, default);
            Check(info.Count == 1, "ReferenceCount." + t.Name);
            int n = 0;
            await foreach (var batch in reference.Read(t, default))
                foreach (var row in batch.Rows)
                {
                    Check(Digests.Hash(row) == S(ods, $"SELECT lower(hex(h)) FROM ods_visible WHERE obj='{t.Name}' AND pk=1"), "Parity." + t.Name);
                    n++;
                }
            Check(n == 1, "Reference");
        }
        await reference.Verify(default);
        Pass("NandaSnapshot parity 40/40");
    }
}
