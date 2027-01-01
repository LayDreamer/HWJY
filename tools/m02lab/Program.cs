using FreeSql;
using Microsoft.AspNetCore.Identity;
using MySqlConnector;
using System.Text.Json;
using ZhonTai.Admin.Core.Configs;
using ZhonTai.Admin.Core.Db;
using ZhonTai.Admin.Domain.User;

const string version = "20261229.602";
const string appliedBy = "A06-M02-Local";
const long orgA = 730602000000001;
var lab = Path.GetFullPath("../Lab");
var manifestRoot = Path.GetFullPath("database/mysql");
var tables = new[] { "mkt_cd_head", "mkt_cd_revision", "mkt_cd_grant", "mkt_cd_receipt", "mkt_cd_access" };
string Secret(string name) => File.ReadAllText(Path.Combine(lab, name + ".key")).Trim();
void Require(bool ok, string stage)
{
    if (!ok) throw new InvalidOperationException("M02." + stage);
}
try
{
    Require(args.Length == 1 && Environment.GetEnvironmentVariable("HWJY_M02_LAB") == "b72f91"
        && Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") == "Development"
        && !Directory.Exists(".git") && File.Exists("src/ZhonTai.sln"), "DevelopmentOnly");
    var state = JsonDocument.Parse(File.ReadAllText(Path.Combine(lab, "state.json"))).RootElement;
    var port = state.GetProperty("port").GetUInt32();
    var uuid = Guid.Parse(state.GetProperty("uuid").GetString()!);
    Require(port is >= 20000 and not (33306 or 33307) && uuid.ToString() == Environment.GetEnvironmentVariable("HWJY_M02_UUID")
        && state.GetProperty("path").GetString() == lab, "Endpoint");
    foreach (var log in args[0] == "Init" ? new[] { true, false } : new[] { false })
    {
        var dbName = log ? "hwjy_m02_log" : "hwjy_m02_main";
        var connection = new MySqlConnectionStringBuilder
        {
            Server = "127.0.0.1", Port = port, Database = dbName, UserID = "m02_migrate",
            Password = Secret("m02_migrate"), SslMode = MySqlSslMode.Required, Pooling = false
        }.ConnectionString;
        using var db = new MySqlConnection(connection);
        db.Open();
        string Read(string sql)
        {
            using var cmd = new MySqlCommand(sql, db);
            return Convert.ToString(cmd.ExecuteScalar()) ?? "";
        }
        Require(Read("SELECT CONCAT(@@server_uuid,'/',database(),'/',current_user())") == $"{uuid}/{dbName}/m02_migrate@%", "Identity");
        Require(Read("SELECT GET_LOCK('m02_private_init',5)") == "1", "Lock");
        var platform = new P0MigrationExecutor(connection, manifestRoot);
        var plan = Path.Combine(manifestRoot, log ? "dev-log.json" : "dev-main.json");
        var completePlan = log ? plan : Path.GetFullPath("database/i01-a06.json");
        string Check(string path, string? prefix = null) =>
            P0ReleasePreflight.Check(db,path,uuid,dbName,"m02_migrate@%",prefix);
        // Only the migrator can move from the verified G0 profile to the isolated M02 release.
        var pre = Check(completePlan, args[0] == "Migrate" ? "20261227.003" : null);
        Require(pre == "Complete" || (args[0] == "Init" && pre == "Empty") ||
            (args[0] == "Migrate" && pre == "Prefix"), "Preflight");
        Console.WriteLine($"Strict {dbName} pre={pre} plan={Path.GetFileName(completePlan)}");
        if (args[0] == "Init")
        {
            var first = platform.Apply(plan, appliedBy);
            platform.Verify(plan);
            Require(platform.Apply(plan, appliedBy).AlreadyApplied, "PlatformReplay");
            if (!log)
            {
                using var orm = new FreeSqlBuilder().UseConnectionString(DataType.MySql, connection).UseAutoSyncStructure(false).Build();
                var seed = new LocalSeed(Secret("admin"));
                await seed.SyncDataAsync(orm, new DbConfig
                {
                    SyncDataPath = Path.GetFullPath("src/modules/admin/ZhonTai.Admin.Host/InitData/Admin")
                }, new AppConfig());
                Require(Read("SELECT COUNT(*) FROM base_user WHERE UserName='admin' AND PasswordEncryptType=1") == "1", "PlatformSeed");
                if (Read("SELECT COUNT(*) FROM base_org WHERE Id IN (730602000000001,730602000000002)") == "0") SeedAccounts(db);
                Require(Read("SELECT COUNT(*) FROM base_user WHERE Id BETWEEN 730602000000021 AND 730602000000024 AND PasswordEncryptType=1") == "4", "Accounts");
                Require(Read("SELECT COUNT(*) FROM base_role WHERE Id BETWEEN 730602000000011 AND 730602000000014 AND DataScope=3") == "4", "Roles");
            }
            Require(Check(pre == "Empty" ? plan : completePlan) == "Complete","PlatformComplete");
            Console.WriteLine($"{dbName} platform P0 verify/repeat OK applied={first.AppliedVersions.Count} tables={Read("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=database()")}");
            continue;
        }
        platform.Verify(plan);
        var root = Path.Combine(manifestRoot, "experiments/marketing/design");
        var file = Path.Combine(root, "main.json");
        var entry = P0MigrationManifest.Load(file).Forward(root).Single();
        Require(entry.Version == version && entry.Path == "main.sql" && entry.RollbackPath == "main.down.sql", "Manifest");
        entry.ValidateRollback(root);
        // Bind both artifacts to the exact release profile checked by the Host.
        var full = P0MigrationManifest.Load(completePlan).Forward(Path.GetDirectoryName(completePlan)!);
        var candidate = full.Single(x => x.Version == version);
        Require(candidate.Checksum == entry.Checksum && candidate.RollbackChecksum == entry.RollbackChecksum, "CandidateBytes");
        var release = new P0MigrationExecutor(connection, root);
        string Counts() => string.Join("/", tables.Select(t => Read($"SELECT COUNT(*) FROM {t}")));
        string Installed() => Read("SELECT CONCAT((SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=database() AND table_name REGEXP '^mkt_cd_'), '/', (SELECT COUNT(*) FROM base_api WHERE Path LIKE '/api/admin/campaign-design/%' AND EnabledLog=1 AND EnabledParams=0 AND EnabledResult=0), '/', (SELECT COUNT(*) FROM base_role_permission WHERE PermissionId BETWEEN 726129602000010 AND 726129602000028))");
        if (args[0] == "Migrate")
        {
            var fresh = !release.Apply(file, appliedBy).AlreadyApplied;
            release.Verify(file);
            Require(Installed() == "5/9/32" && Check(completePlan) == "Complete", "Metadata");
            Require(release.Apply(file, appliedBy).AlreadyApplied, "M02Replay");
            Console.WriteLine($"M02 {version} P0 apply fresh={fresh} checksum={entry.Checksum} metadata tables/api/roles={Installed()} replay=0");
            if (fresh)
            {
                Require(Counts() == "0/0/0/0/0", "NonEmpty");
                release.Rollback(file, version, appliedBy);
                Require(Installed() == "0/0/0" && Read("SELECT COUNT(*) FROM base_user WHERE Id BETWEEN 730602000000021 AND 730602000000024") == "4", "Rollback");
                Console.WriteLine("Empty rollback OK tables/api/roles=0/0/0 accounts=4");
                release.Recover(file, version, appliedBy);
                release.Verify(file);
                Require(Installed() == "5/9/32" && Counts() == "0/0/0/0/0" && release.Apply(file, appliedBy).AlreadyApplied, "Recover");
                Console.WriteLine("P0 recover/repeat OK tables/api/roles=5/9/32");
            }
        }
        else if (args[0] == "Guard")
        {
            // Use a SELECT-only connection on a populated lab. MySQL must reject at the first statement
            // (1242), before any DML or DDL. A permission denial is NOT a passing test.
            release.Verify(file);
            var before = Counts();
            Require(before != "0/0/0/0/0", "NeedPopulatedLab");
            var probe = new MySqlConnectionStringBuilder(connection) { UserID = "m02_probe", Password = Secret("m02_probe") };
            using var probeDb = new MySqlConnection(probe.ConnectionString);
            probeDb.Open();
            using var verify = new MySqlCommand("SELECT CONCAT(@@server_uuid,'/',database(),'/',current_user())", probeDb);
            Require(verify.ExecuteScalar()?.ToString() == $"{uuid}/{dbName}/m02_probe@%", "ProbeIdentity");
            using var rollback = new MySqlCommand(File.ReadAllText(Path.Combine(root, entry.RollbackPath!)), probeDb);
            try { rollback.ExecuteNonQuery(); throw new InvalidOperationException("M02.GuardMissing"); }
            catch (MySqlException error) when (error.Number == 1242) { }
            release.Verify(file);
            Require(before == Counts() && Installed() == "5/9/32", "GuardDrift");
            Console.WriteLine($"Populated down SQL rejected at first statement (1242), counts={before}, history remains succeeded");
        }
        else if (args[0] == "PrepareProbe")
        {
            release.Verify(file);
            using var tx = db.BeginTransaction();
            using var setup = new MySqlCommand("""
                INSERT INTO base_org (Id,ParentId,Name,Code,MemberCount,Enabled,Sort,IsDeleted)
                SELECT 730602000000003,0,'组织切换探针','M02-C',0,1,3,0 WHERE NOT EXISTS (SELECT 1 FROM base_org WHERE Id=730602000000003);
                INSERT INTO base_role(Id,ParentId,Name,Code,Type,DataScope,Hidden,Sort,IsDeleted)
                SELECT 730602000000015,0,'乙组织临时复核','M02-Probe',2,3,1,5,0 WHERE NOT EXISTS (SELECT 1 FROM base_role WHERE Id=730602000000015);
                INSERT INTO base_user(Id,UserName,Name,Avatar,Password,PasswordEncryptType,OrgId,Type,Enabled,IsDeleted)
                SELECT 730602000000025,'m02probe','乙组织临时复核','/g1-local-avatar.svg',@hash,1,730602000000002,1,0,0
                WHERE NOT EXISTS (SELECT 1 FROM base_user WHERE Id=730602000000025);
                INSERT INTO base_user_org(Id,UserId,OrgId,IsManager) SELECT 730602000000025,730602000000025,730602000000002,0
                WHERE NOT EXISTS (SELECT 1 FROM base_user_org WHERE Id=730602000000025);
                INSERT INTO base_role_permission(Id,RoleId,PermissionId)
                SELECT 150000000000000+Id,730602000000015,Id FROM base_permission
                WHERE (Id IN (161227168497733,161227168763974,726129602000010,726129602000020,726129602000025) OR Path='/platform/workbench')
                AND NOT EXISTS (SELECT 1 FROM base_role_permission WHERE RoleId=730602000000015);
                INSERT INTO base_user_role(Id,UserId,RoleId) VALUES(730602000000025,730602000000025,730602000000015);
                UPDATE base_user SET Enabled=1 WHERE Id=730602000000025 AND UserName='m02probe' AND OrgId=730602000000002 AND Enabled=0;
                SELECT ROW_COUNT();
                """,db,tx);
            setup.Parameters.AddWithValue("@hash", new PasswordHasher<UserEntity>().HashPassword(new UserEntity { UserName="m02probe" }, Secret("m02probe")));
            Require(Convert.ToInt32(setup.ExecuteScalar()) == 1, "ProbeActivation");
            tx.Commit();
            Console.WriteLine("Synthetic second-organization reviewer ready");
        }
        else if (args[0] == "Report")
        {
            release.Verify(file);
            Console.WriteLine($"P0 verify OK tables/api/roles={Installed()} head/revision/grant/receipt/access={Counts()}");
        }
        else throw new InvalidOperationException("M02.Action");
        Require(Check(completePlan) == "Complete","Complete");
        Console.WriteLine($"Strict {dbName} post=Complete plan={Path.GetFileName(completePlan)}");
    }
    return 0;
}
catch (Exception ex)
{
    var safe = ex is MySqlException sql ? $"mysql={sql.Number}" :
        ex.Message.StartsWith("M02.", StringComparison.Ordinal) ||
        ex.Message.StartsWith("Release preflight rejected: ", StringComparison.Ordinal) ||
        ex.Message == "Release manifest drift." ? ex.Message : ex.GetType().Name;
    var frame = new System.Diagnostics.StackTrace(ex,true).GetFrames().FirstOrDefault();
    Console.Error.WriteLine($"Stage={frame?.GetMethod()?.DeclaringType?.Name} line={frame?.GetFileLineNumber()}");
    Console.Error.WriteLine($"Lab check failed ({safe}), line={new System.Diagnostics.StackTrace(ex,true).GetFrames().FirstOrDefault(f=>f.GetFileName()?.EndsWith("Program.cs")==true)?.GetFileLineNumber()}");
    return 1;
}

void SeedAccounts(MySqlConnection db)
{
    using var tx = db.BeginTransaction();
    using (var init = new MySqlCommand("""
        INSERT INTO base_org(Id,ParentId,Name,Code,MemberCount,Enabled,Sort,IsDeleted) VALUES
          (730602000000001,0,'甲组织（演练）','M02-A',3,1,1,0),
          (730602000000002,0,'乙组织（演练）','M02-B',1,1,2,0);
        INSERT INTO base_role(Id,ParentId,Name,Code,Type,DataScope,Hidden,Sort,IsDeleted) VALUES
          (730602000000011,0,'活动配置员','M02-Owner',2,3,0,1,0),
          (730602000000012,0,'活动复核员','M02-Reviewer',2,3,0,2,0),
          (730602000000013,0,'内部体验员','M02-Viewer',2,3,0,3,0),
          (730602000000014,0,'乙组织配置员','M02-Foreign',2,3,0,4,0);
        INSERT INTO base_role_permission(Id,RoleId,PermissionId)
        SELECT (r.Id-730602000000000)*10000000000000+p.Id,r.Id,p.Id FROM base_role r CROSS JOIN base_permission p
        WHERE r.Id BETWEEN 730602000000011 AND 730602000000014 AND (p.Id IN (161227168497733,161227168763974) OR p.Path='/platform/workbench');
        """, db, tx)) init.ExecuteNonQuery();
    var users = new[] { "owner", "reviewer", "viewer", "foreignorg" };
    for (var n=0; n<users.Length; n++)
    {
        var name = users[n];
        using var cmd = new MySqlCommand("""
            INSERT INTO base_user(Id,UserName,Name,Avatar,Password,PasswordEncryptType,OrgId,Type,Enabled,IsDeleted)
            VALUES(@id,@name,@name,'/g1-local-avatar.svg',@hash,1,@org,1,1,0);
            INSERT INTO base_user_org(Id,UserId,OrgId,IsManager) VALUES (@id,@id,@org,0);
            INSERT INTO base_user_role(Id,UserId,RoleId) VALUES (@id,@id,@role);
            """, db, tx);
        cmd.Parameters.AddWithValue("@id", 730602000000021L + n);
        cmd.Parameters.AddWithValue("@org", n == 3 ? orgA + 1 : orgA);
        cmd.Parameters.AddWithValue("@role", 730602000000011L + n);
        cmd.Parameters.AddWithValue("@name", name);
        cmd.Parameters.AddWithValue("@hash", new PasswordHasher<UserEntity>().HashPassword(new UserEntity { UserName = name }, Secret(name)));
        cmd.ExecuteNonQuery();
    }
    tx.Commit();
}
