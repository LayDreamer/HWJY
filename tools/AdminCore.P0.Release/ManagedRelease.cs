using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FreeSql;
using MySqlConnector;
using ZhonTai.Admin.Core.Configs;
using ZhonTai.Admin.Core.Db;

// This front end is deliberately restricted to the Windows ci-mysql lifecycle.
// Selection comes from the checked-in compiler, never from command-line SQL or a manifest path.
internal static class ManagedRelease
{
    private sealed class Rejected(string reason) : Exception(reason);
    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new Rejected(reason);
    }

    private static string Env(string name) =>
        Environment.GetEnvironmentVariable(name) ?? throw new Rejected("缺少受控注入 " + name);

    public static int Run(string[] args, string? legacy = null)
    {
        try { Execute(args, legacy); return 0; }
        catch (Rejected e) { Console.Error.WriteLine("BLOCK " + e.Message); }
        catch (MySqlException e) { Console.Error.WriteLine($"BLOCK MySQL {e.Number}，请核对身份、权限、部分 DDL 与历史状态。"); }
        catch (InvalidOperationException e) when (e.Message.StartsWith("Another P0 migration"))
        { Console.Error.WriteLine("BLOCK P0 迁移锁已占用"); }
        catch (Exception e) { Console.Error.WriteLine("BLOCK " + e.GetType().Name + "，停止操作，检查清单、实例证明、结构和恢复点。"); }
        return 1;
    }

    private static void Execute(string[] args, string? legacy)
    {
        Require(args.Length == 6, "参数数量");
        var (op, profile, target, version, confirm, trial) = (args[0], args[1], args[2], args[3], args[4], args[5]);
        bool write = op is "init" or "upgrade" or "rollback" or "recover";
        bool undo = op is "rollback" or "recover";
        Require(write || op is "plan" or "status" or "verify", "未知操作");
        Require(!write || confirm == "yes", "写操作必须显式确认");
        Require((undo == (version != "-") || op == "plan") && Regex.IsMatch(profile, "^[a-z]+$"), "目标版本或环境无效");
        var start = new ProcessStartInfo("python") {
            UseShellExecute = false, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8,
            ArgumentList = { "-I", "tools/db/catalog.py", "compile", profile }
        };
        using var child = Process.Start(start)!;
        var json = child.StandardOutput.ReadToEnd();
        child.WaitForExit();
        Require(child.ExitCode == 0, "离线检查未通过");
        using var doc = JsonDocument.Parse(json);
        var spec = doc.RootElement;
        Require(spec.GetProperty("database").GetString() == target, "数据库与环境不匹配");
        Require(!spec.GetProperty("trial").GetBoolean() || trial == "yes", "实验需显式授权");
        var source = spec.GetProperty("source").GetString()!;
        if (legacy != null)
        {
            Require(File.ReadAllBytes(source).SequenceEqual(File.ReadAllBytes(legacy)), "旧清单不匹配，拒绝替换");
            Require(!spec.GetProperty("migrations").EnumerateArray().Any(e => e.TryGetProperty("check", out _)),
                "已有扩展，请使用统一命令审阅完整计划");
        }
        var manifest = JsonSerializer.Deserialize<P0MigrationManifest>(json, JsonSerializerOptions.Web)!;
        string root = Path.GetFullPath("database");
        var chain = manifest.Forward(root);
        var meta = spec.GetProperty("migrations").EnumerateArray().ToDictionary(x => x.GetProperty("version").GetString()!);
        var checks = new Dictionary<string, string>();
        var tables = new Dictionary<string, string[]>();
        foreach (var e in chain)
        {
            if (e.RollbackPath != null) e.ValidateRollback(root);
            var bytes = File.ReadAllBytes(Path.Combine(root, e.Path));
            Require(Convert.ToHexString(SHA256.HashData(bytes)).Equals(e.Checksum, StringComparison.OrdinalIgnoreCase), "正向摘要改变");
            tables[e.Version] = Regex.Matches(Encoding.UTF8.GetString(bytes),
                @"(?im)^\s*create\s+table\s+(?:if\s+not\s+exists\s+)?\x60?(\w+)").Select(m => m.Groups[1].Value).ToArray();
            var item = meta[e.Version];
            if (!item.TryGetProperty("check", out var check)) continue;
            var data = File.ReadAllBytes(Path.Combine(root, check.GetString()!));
            Require(Convert.ToHexStringLower(SHA256.HashData(data)) == item.GetProperty("checkHash").GetString(), "验证摘要改变");
            checks.Add(e.Version, Encoding.UTF8.GetString(data));
        }

        var settings = new MySqlConnectionStringBuilder(Env("ADMINCORE_RELEASE_MYSQL")) { Pooling = false };
        var uuid = Guid.Parse(Env("ADMINCORE_ACCEPTANCE_SERVER_UUID"));
        var dataDir = Path.GetFullPath(Env("ADMINCORE_ACCEPTANCE_DATA_DIRECTORY")).TrimEnd('\\','/');
        using var proof = JsonDocument.Parse(File.ReadAllText(Env("ADMINCORE_ACCEPTANCE_INSTANCE_STATE")));
        var state = proof.RootElement;
        Require(uuid != Guid.Empty && state.GetProperty("serverUuid").GetGuid() == uuid &&
            state.GetProperty("port").GetInt32() == 33306 && state.GetProperty("dataDirectory").GetString() == dataDir &&
            settings is { Server: "127.0.0.1", Port: 33306, SslMode: MySqlSslMode.Required, ConnectionProtocol: MySqlConnectionProtocol.Sockets }
            && settings.Database == target && !settings.AllowLoadLocalInfile, "实例证明不匹配");
        using var process = Process.GetProcessById(state.GetProperty("processId").GetInt32());
        Require(process.MainModule?.FileName == state.GetProperty("executable").GetString() &&
            process.StartTime.ToUniversalTime() == state.GetProperty("startedAt").GetDateTime().ToUniversalTime(), "进程证明不匹配");
        string user = profile switch {
            "units" => "hwjy_a04_migrate", "design" => "m02_migrate", "traceability" => "ct_migrate",
            "inventory" or "channel" => "a05_migrate", "collection" or "ods" => "g1_migrate",
            "catalog" => "hwjy_migrate", "messaging" => "g2_migrate", _ => "admincore_acceptance"
        };
        Require(settings.UserID == user, "迁移账号不匹配");
        if (profile == "channel") Require(Env("HWJY_CHANNEL_LAB") == "synthetic-v1", "渠道试验开关");
        if (op == "init" && chain.Any(e => e.Version == "20261227.003"))
            Require(Env("HWJY_DB_SEED_PASSWORD").Length >= 20, "需独立种子凭据");
        Console.WriteLine($"profile={profile} database={target} target={chain[^1].Version} action={op}");
        string Identity(MySqlConnection db)
        {
            using var cmd = new MySqlCommand("SELECT @@server_uuid, @@port, @@datadir, DATABASE(), CURRENT_USER(), @@lower_case_table_names", db);
            using var reader = cmd.ExecuteReader();
            Require(reader.Read() && reader.GetString(0) == uuid.ToString() && reader.GetInt32(1) == 33306 &&
                Path.GetFullPath(reader.GetString(2)).TrimEnd('\\','/') == dataDir && reader.GetString(3) == target &&
                reader.GetInt32(5) == 1 && (user == "admincore_acceptance"
                    ? reader.GetString(4) is "admincore_acceptance@localhost" or "admincore_acceptance@127.0.0.1"
                    : reader.GetString(4) == user + "@%"), "服务端身份不匹配");
            return reader.GetString(4);
        }
        static long Count(MySqlConnection db, string sql)
        {
            using var cmd = new MySqlCommand(sql, db);
            return Convert.ToInt64(cmd.ExecuteScalar());
        }
        void Objects(MySqlConnection db, HashSet<string> applied)
        {
            P0ReleasePreflight.CheckObjects(db, Path.GetFileName(source), applied);
            foreach (var v in applied)
            {
                foreach (var table in tables[v])
                    Require(Count(db, $"SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_type='BASE TABLE' AND table_name='{table}'") == 1, "缺表 " + table);
                if (checks.TryGetValue(v, out var check)) Require(Count(db, check) == 1, "增量验证失败 " + v);
            }
            if (applied.Contains("20261227.003"))
                Require(Count(db, "SELECT COUNT(*) FROM information_schema.statistics WHERE table_schema=DATABASE() AND table_name='pub_g0_category' AND index_name='ux_g0_category' AND non_unique=0") == 3 &&
                    Count(db, "SELECT COUNT(*) FROM base_user WHERE UserName='admin' AND PasswordEncryptType=1 AND Enabled=1") == 1, "分类唯一索引或平台种子异常");
            if (applied.Contains("20261227.201"))
                Require(Count(db,"SELECT COUNT(*) FROM information_schema.statistics WHERE table_schema=DATABASE() AND table_name='pub_outbox' AND index_name='ux_delivery' AND non_unique=0") == 2,"消息索引异常");
        }

        void Inspect(MySqlConnection db, string action)
        {
            var account = Identity(db);
            var has = Count(db, "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_type='BASE TABLE' AND table_name='p0_schema_migration'") == 1;
            var applied = new HashSet<string>();
            bool rolled = false;
            if (!has)
            {
                var objects = Count(db, """
                    SELECT (SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE()) +
                           (SELECT COUNT(*) FROM information_schema.routines WHERE routine_schema=DATABASE()) +
                           (SELECT COUNT(*) FROM information_schema.events WHERE event_schema=DATABASE())
                    """);
                if (objects > 0 && action is "plan" or "status")
                {
                    using var list = new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema=DATABASE()", db);
                    using var rows = list.ExecuteReader();
                    var actual = new HashSet<string>();
                    while (rows.Read()) actual.Add(rows.GetString(0));
                    var expected = tables.Values.SelectMany(x => x).ToHashSet();
                    Console.WriteLine($"untracked={objects} extraTables={actual.Except(expected).Count()} missing={string.Join(',',expected.Except(actual))}");
                }
                Require(objects == 0, $"未知历史，已有 {objects} 个对象。仅可盘点、人工比对及恢复演练，禁止认领");
                Require(action is "init" or "plan" or "status", "空库只能 init");
            }
            else
            {
                Require(action != "init", "非空库拒绝初始化");
                using var cmd = new MySqlCommand("SELECT Version,Checksum,Status,FinishedAt,Error FROM p0_schema_migration ORDER BY Id", db);
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    Require(!rolled && applied.Count < chain.Count, "存在多余历史或后继版本");
                    var entry = chain[applied.Count];
                    Require(reader.GetString(0) == entry.Version && reader.GetString(1).Equals(entry.Checksum, StringComparison.OrdinalIgnoreCase), "历史顺序或摘要不符，期望 " + entry.Version);
                    if (reader.GetString(2) == "RolledBack")
                    {
                        Require(!reader.IsDBNull(3) && reader.IsDBNull(4), "回退记录异常");
                        rolled = true;
                        Console.WriteLine("RolledBack " + entry.Version + "，需 recover");
                        continue;
                    }
                    Require(reader.GetString(2) == "Succeeded" && !reader.IsDBNull(3) && reader.IsDBNull(4),
                        entry.Version + " 未成功，停止写入，保留现场并从匹配备份另库恢复，禁止补记或重放");
                    applied.Add(entry.Version);
                }
                Require(applied.Count > 0, "空白历史拒绝接管");
            }
            Console.WriteLine($"current={(applied.Count == 0 ? "empty" : chain[applied.Count-1].Version)} pending={chain.Count-applied.Count}");
            foreach (var e in chain.Skip(applied.Count))
                Console.WriteLine($"{e.Version} {e.Path} depends={string.Join(',',e.DependsOn)} DDL隐式提交 {meta[e.Version].GetProperty("policy")}");
            Objects(db, applied);
            if (action == "upgrade" && !applied.Contains("20261227.003") && chain.Any(e => e.Version == "20261227.003"))
                Require(Env("HWJY_DB_SEED_PASSWORD").Length >= 20, "需独立种子凭据");
            if (!has || applied.Count == chain.Count && checks.Count == 0)
                P0ReleasePreflight.Check(db, source, uuid, target, account);
            if (action == "plan" && version != "-")
            {
                var step = chain.SingleOrDefault(e => e.Version == version);
                Require(step != null, "未登记的目标版本");
                bool eligible = !rolled && applied.Count == chain.Count && chain[^1].Version == version &&
                    checks.ContainsKey(version) && Count(db, $"SELECT EXISTS(SELECT 1 FROM {chain[^1].Name})") == 0;
                Console.WriteLine($"rollback={version} allowed={eligible} depends={string.Join(',',step!.DependsOn)} " +
                    $"successors={string.Join(',',chain.SkipWhile(x => x != step).Skip(1).Select(x => x.Version))} " +
                    $"risk=高风险，删除数据不可逆 policy={meta[version].GetProperty("policy")} file={step.RollbackPath}");
            }
            if (action == "verify") Require(applied.Count == chain.Count, "尚未到达目标");
            if (action is "status" or "plan" or "verify") return;
            if (undo)
            {
                Require(checks.ContainsKey(version) && chain[^1].Version == version &&
                        applied.Count == chain.Count - (rolled ? 1 : 0) && rolled == (action == "recover"),
                        "仅允许已登记增量末版，依赖、专用安装器、业务历史或状态阻断操作");
                var item = chain[^1];
                Console.WriteLine($"version={version} depends={string.Join(',',item.DependsOn)} {item.RollbackPath} 高风险，仅空表");
                if (!rolled)
                {
                    // Exclude concurrent writers until the reviewed single-table DROP executes.
                    using var tablesLock = new MySqlCommand($"LOCK TABLES p0_schema_migration WRITE, {item.Name} WRITE", db);
                    tablesLock.ExecuteNonQuery();
                    Require(Count(db, $"SELECT EXISTS(SELECT 1 FROM {item.Name})") == 0, "有业务数据，拒绝删除");
                }
            }
            else Require(!rolled, "已回退，需显式 recover");
        }

        void After(MySqlConnection db, string v)
        {
            if (v == "20261227.003")
            {
                using var app = new FreeSqlBuilder().UseConnectionString(DataType.MySql, settings.ConnectionString).UseAutoSyncStructure(false).Build();
                new LocalSeed(Env("HWJY_DB_SEED_PASSWORD")).SyncDataAsync(app, new DbConfig {
                    SyncDataPath = Path.GetFullPath("src/modules/admin/ZhonTai.Admin.Host/InitData/Admin")
                },new AppConfig()).GetAwaiter().GetResult();
            }
            // A successful SQL command alone is insufficient. Validate the exact prefix
            // before recording success or allowing a dependent migration.
            var prefix = chain.TakeWhile(e => e.Version != v).Select(e => e.Version).Append(v).ToHashSet();
            Objects(db, prefix);
        }

        if (undo) Require(checks.ContainsKey(version) && chain[^1].Version == version,
            "已保护的历史迁移或有后继依赖，不能通用回退或恢复");
        if (write)
        {
            var executor = new P0MigrationExecutor(settings.ConnectionString, root, manifest, db => Inspect(db, op), After);
            if (op == "rollback") executor.Rollback(source,version,"managed");
            else if (op == "recover") executor.Recover(source,version,"managed");
            else Console.WriteLine("applied=" + string.Join(',',executor.Apply(source,"managed").AppliedVersions));
        }
        using var verify = new MySqlConnection(settings.ConnectionString);
        verify.Open();
        Inspect(verify, write ? op == "rollback" ? "status" : "verify" : op);
        Console.WriteLine("PASS " + op);
    }
}
