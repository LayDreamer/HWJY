using FreeSql;
using Microsoft.AspNetCore.Identity;
using MySqlConnector;
using ZhonTai.Admin.Core.Configs;
using ZhonTai.Admin.Core.Db;
using ZhonTai.Admin.Domain.User;

const string version = "20261229.403";
const string tables = "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name IN ('std_ur_scope','std_ur_line','std_ur_event','std_ur_command')";
const string permissions = "SELECT COUNT(*) FROM base_permission WHERE Id BETWEEN 740403000000100 AND 740403000000110";
var root = Path.GetFullPath("database/mysql");
var manifest = Path.GetFullPath("database/i01-a04.json");
var stage = "input";
try
{
    if (args.Length != 3 || args[0] is not ("Init" or "Install" or "RejectRollback") ||
        !Guid.TryParseExact(args[1], "D", out _) || !ushort.TryParse(args[2], out var port) || port < 36000 ||
        !File.Exists("../baseline.json") || Directory.Exists(".git")) throw new InvalidOperationException();
    foreach (var kind in new[] { "log", "main" })
    {
        stage = kind + "-identity";
        var db = $"hwjy_a04_{kind}";
        var cs = new MySqlConnectionStringBuilder {
            Server = "127.0.0.1", Port = port, UserID = "hwjy_a04_migrate", Password = Secret("migrate"), Database = db,
            SslMode = MySqlSslMode.Required, Pooling = false
        }.ConnectionString;
        using var sql = new MySqlConnection(cs);
        sql.Open();
        string Scalar(string query) => new MySqlCommand(query, sql).ExecuteScalar()?.ToString();
        void Verify(string query, int expected) {
            if (Scalar(query) != expected.ToString()) throw new InvalidOperationException();
        }
        if (Scalar("SELECT CONCAT(@@server_uuid,'/',DATABASE(),'/',CURRENT_USER())") != $"{args[1]}/{db}/hwjy_a04_migrate@%") throw new InvalidOperationException();
        Verify("SELECT GET_LOCK('a04_d03_init',0)", 1);
        var exec = new P0MigrationExecutor(cs, Path.GetFullPath("database"));
        var dev = new P0MigrationExecutor(cs, root);
        var baseline = Path.Combine(root, $"dev-{kind}.json");
        string Preflight() => P0ReleasePreflight.Check(sql,
            kind == "main" ? Path.GetFullPath("database/i01-a04.json") : baseline,
            Guid.Parse(args[1]), db, "hwjy_a04_migrate@%", kind == "main" ? "20261227.003" : null);
        var phase = Preflight();
        if (args[0] == "RejectRollback" && phase != "Complete") throw new InvalidOperationException();
        Console.WriteLine($"{kind} preflight={phase}");
        stage = kind + "-base";
        if (args[0] != "RejectRollback") {
            var first = dev.Apply(baseline, "A04-D03 lab");
            dev.Verify(baseline);
            var again = dev.Apply(baseline, "A04-D03 repeat");
            if (!again.AlreadyApplied) throw new InvalidOperationException();
            Console.WriteLine($"{kind} verified target={first.TargetVersion} applied={first.AppliedVersions.Count} repeat=0");
        }
        if (kind != "main") {
            if (Preflight() != "Complete") throw new InvalidOperationException();
            continue;
        }
        if (args[0] == "RejectRollback") {
            stage = "protected-rollback";
            exec.Verify(manifest);
            string Snapshot() => string.Join("/", new[] {"std_ur_line", "std_ur_event", "std_ur_command", "std_ur_scope"}
                .Select(t => Scalar($"SELECT COUNT(*) FROM {t}")).Append(Scalar(permissions)));
            var before = Snapshot();
            if (before.StartsWith("0/")) throw new InvalidOperationException();
            try {
                exec.Rollback(manifest, version, "A04-D03 protected");
                throw new InvalidOperationException();
            } catch (MySqlException e) when (e.Number == 3819) {
                exec.Verify(manifest);
                if (before != Snapshot()) throw new InvalidOperationException();
                Console.WriteLine($"rollback blocked MySQL 3819, unchanged lines/events/commands/scopes/permissions={before}");
            }
            continue;
        }
        stage = "native-seed";
        using (var app = new FreeSqlBuilder().UseConnectionString(DataType.MySql, cs).UseAutoSyncStructure(false).Build()) {
            await new LocalSeed(Secret("admin")).SyncDataAsync(app, new DbConfig {
                SyncDataPath = Path.GetFullPath("src/modules/admin/ZhonTai.Admin.Host/InitData/Admin")
            }, new AppConfig());
        }
        Verify("SELECT COUNT(*) FROM base_user WHERE UserName='admin' AND PasswordEncryptType=1 AND Enabled=1", 1);
        if (args[0] == "Init") {
            if (Preflight() is not ("Prefix" or "Complete")) throw new InvalidOperationException();
            continue;
        }
        stage = "unit-upgrade";
        var item = P0MigrationManifest.Load(manifest).Forward(Path.GetFullPath("database")).Last();
        if (item.Version != version) throw new InvalidOperationException();
        item.ValidateRollback(Path.GetFullPath("database"));
        var installed = exec.Apply(manifest, "A04-D03 lab");
        exec.Verify(manifest);
        Verify(tables, 4);
        Verify(permissions, 11);
        if (!installed.AlreadyApplied)
        {
            stage = "unit-rollback";
            foreach (var t in new[]{"std_ur_scope","std_ur_command","std_ur_line","std_ur_event"}) Verify($"SELECT COUNT(*) FROM {t}", 0);
            exec.Rollback(manifest, version, "A04-D03 empty");
            Verify(tables, 0);
            Verify(permissions, 0);
            Verify("SELECT COUNT(*) FROM base_user WHERE UserName='admin'", 1);
            Verify("SELECT COUNT(*) FROM p0_schema_migration WHERE Version='20261229.403' AND Status='RolledBack'", 1);
            stage = "unit-recovery";
            exec.Recover(manifest, version, "A04-D03 empty recovery");
            exec.Verify(manifest);
            Verify(tables, 4);
            Verify(permissions, 11);
            Console.WriteLine($"{version} empty rollback and recovery verified, tables=4/0/4 permissions=11/0/11 base user preserved");
        }
        stage = "unit-repeat";
        if (!exec.Apply(manifest, "A04-D03 repeat").AlreadyApplied) throw new InvalidOperationException();
        stage = "fixtures";
        if (Preflight() != "Complete") throw new InvalidOperationException();
        Seed(sql);
        Verify("SELECT COUNT(*) FROM base_user WHERE Id BETWEEN 726122904000011 AND 726122904000014 AND Type=1", 4);
        Console.WriteLine($"{version} repeat=0, dedicated ordinary users=4, roles={Scalar("SELECT COUNT(*) FROM base_role WHERE Id BETWEEN 726122904000021 AND 726122904000024")} grants={Scalar("SELECT COUNT(*) FROM std_ur_scope")}");
    }
    return 0;
}
catch (Exception e) {
    Console.Error.WriteLine($"lab failed stage={stage} type={e.GetType().Name} mysql={(e as MySqlException)?.Number} (details suppressed)");
    return 1;
}

static string Secret(string name) => File.ReadAllText($"../private/{name}.key").Trim();

static void Seed(MySqlConnection db)
{
    using var tx = db.BeginTransaction();
    var org = new MySqlCommand("SELECT COUNT(*) FROM base_org WHERE Id=726122904000002", db, tx);
    if (Convert.ToInt32(org.ExecuteScalar()) == 0)
        new MySqlCommand("INSERT INTO base_org(Id,ParentId,Name,Code,MemberCount,Enabled,Sort,IsDeleted) VALUES(726122904000002,0,'乙组织（合成）','A04-SYN-B',1,1,2,0)", db, tx).ExecuteNonQuery();
    foreach (var (name, index) in new[] { ("maker",1), ("reviewer",2), ("other",3), ("reader",4) })
    {
        var user = 726122904000010L + index;
        var role = 726122904000020L + index;
        using var existing = new MySqlCommand("SELECT UserName FROM base_user WHERE Id=@id FOR UPDATE", db, tx);
        existing.Parameters.AddWithValue("@id", user);
        if (existing.ExecuteScalar() is string current)
        {
            if (current != name) throw new InvalidOperationException();
            // A second installation must not reverse revocations or re-enable a user.
            continue;
        }
        using var cmd = new MySqlCommand("""
            INSERT INTO base_role(Id,ParentId,Name,Code,Type,DataScope,Hidden,Sort,IsDeleted)
            VALUES(@role,336557578817605,CONCAT('A04-',@name),CONCAT('a04-',@name),2,3,0,1,0);
            INSERT INTO base_user(Id,UserName,Name,Avatar,Password,PasswordEncryptType,OrgId,Type,Enabled,IsDeleted)
            VALUES(@id,@name,@display,'/g1-local-avatar.svg',@hash,1,@org,1,1,0);
            INSERT INTO base_user_org(Id,UserId,OrgId,IsManager) VALUES(@id,@id,@org,0);
            INSERT INTO base_user_role(Id,UserId,RoleId) VALUES(@id,@id,@role);
            INSERT INTO base_role_permission(Id,RoleId,PermissionId)
              SELECT @offset+ROW_NUMBER() OVER(ORDER BY Id),@role,Id FROM base_permission
              WHERE (Id IN (161227168497733,161227168763974) OR Path='/platform/workbench'
              OR Id BETWEEN 740403000000100 AND @last) AND Enabled=1 AND IsDeleted=0;
            INSERT INTO std_ur_scope(org_id,subject_id,role_id,source_instance,enabled)
            VALUES(@org,@subject,@role,'SYN-A',1),(@org,@subject,@role,'SYN-B',1);
            """, db, tx);
        cmd.Parameters.AddWithValue("@name", name);
        cmd.Parameters.AddWithValue("@display", new[] {"甲·提报","甲·复核","乙·核查","甲·只读"}[index-1]);
        cmd.Parameters.AddWithValue("@hash", new PasswordHasher<UserEntity>().HashPassword(new UserEntity {UserName=name}, Secret(name)));
        cmd.Parameters.AddWithValue("@id", user);
        cmd.Parameters.AddWithValue("@role", role);
        cmd.Parameters.AddWithValue("@org", index == 3 ? 726122904000002L : 189097691009093L);
        cmd.Parameters.AddWithValue("@subject", index == 3 ? 402 : 401);
        cmd.Parameters.AddWithValue("@offset", 726122904010000L + 100 * index);
        cmd.Parameters.AddWithValue("@last", index == 4 ? 740403000000104L : 740403000000110L);
        cmd.ExecuteNonQuery();
    }
    tx.Commit();
}
