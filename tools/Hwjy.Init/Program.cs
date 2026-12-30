using FreeSql;
using Microsoft.AspNetCore.Identity;
using MySqlConnector;
using ZhonTai.Admin.Core.Configs;
using ZhonTai.Admin.Core.Db;
using ZhonTai.Admin.Domain.User;
using ZhonTai.Admin.Domain.UserRole;
using ZhonTai.Admin.Domain.PermissionApi;
using ZhonTai.Admin.Repositories;

var uuid = Guid.Parse(args[0]);
string secret(string name) => File.ReadAllText(Path.Combine(args[1], name)).Trim();
var host = args[2];
var port = uint.Parse(args[3]);
var rehearsal = port == 33307 || host == "trialdb";
if (!(host is "mysql" or "trialdb" && port == 3306 || host == "127.0.0.1" && port is 3306 or 33307))
    throw new InvalidOperationException("Unexpected endpoint");
if (args.Contains("--rollback"))
{
    if (args is not [_, _, "127.0.0.1", "33307", "--pub01", "--rollback"])
        throw new InvalidOperationException("Use the PUB-01 installer for rollback.");
    using var identity = System.Text.Json.JsonDocument.Parse(File.ReadAllText(".pub01/identity.json"));
    var proof = identity.RootElement;
    var project = proof.GetProperty("project").GetString();
    if (!System.Text.RegularExpressions.Regex.IsMatch(project, "^hwjyt[a-f0-9]{32}$") ||
        Path.GetFullPath(args[1]) != Path.GetFullPath(Path.Combine(".pub01", project)) ||
        proof.GetProperty("serverUuid").GetGuid() != uuid || proof.GetProperty("port").GetUInt32() != port ||
        !P0MigrationExecutor.IsCatalogRollbackWindowOpen(uuid))
    {
        Console.Error.WriteLine("PUB-01 rollback requires the active stopped trial installer.");
        Environment.ExitCode = 1;
        return;
    }
}
foreach (var log in new[] { false, true })
{
    var database = log ? "admincore_host_log" : "admincore_host";
    var cs = new MySqlConnectionStringBuilder {
        Server = host, Port = port, Database = database, UserID = "hwjy_migrate",
        Password = secret("migrate"), SslMode = MySqlSslMode.Required, Pooling = false
    }.ConnectionString;
    using var conn = new MySqlConnection(cs);
    conn.Open();
    string Scalar(string sql) => new MySqlCommand(sql,conn).ExecuteScalar()?.ToString();
    void Check()
    {
        if (Scalar("select concat(@@server_uuid,'/',database(),'/',current_user())") != $"{uuid}/{database}/hwjy_migrate@%")
            throw new InvalidOperationException("Wrong DB identity");
    }
    Check();
    if (Scalar("select get_lock('hwjy_init',10)") != "1") throw new Exception("Busy");
    var root = Path.GetFullPath("database/mysql");
    var path = Path.Combine(root, log ? "dev-log.json" : "dev-main.json");
    var executor = new P0MigrationExecutor(cs,root);
    if (!log && args.Contains("--pub01"))
    {
        if (host != "127.0.0.1" || port != 33307 || !Path.GetFileName(args[1]).StartsWith("hwjyt"))
            throw new InvalidOperationException("PUB-01 is restricted to the dedicated rehearsal.");
        path = Path.Combine(root, "pub01-main.json");
        const string version = "20261229.301";
        if (args.Contains("--rollback"))
        {
            executor.RollbackStoppedCatalog(conn, uuid, secret("app"));
            Console.WriteLine("PUB-01 rolled back");
            return;
        }
        if (args.Contains("--recover")) executor.Recover(path, version, "PUB-01");
        var phase = P0ReleasePreflight.Check(conn, path, uuid, database, "hwjy_migrate@%", "20261227.003");
        if (phase == "Empty") throw new InvalidOperationException("PUB-01 requires platform seed installation.");
        var pub = executor.Apply(path, "PUB-01");
        if (P0ReleasePreflight.Check(conn, path, uuid, database, "hwjy_migrate@%") != "Complete")
            throw new InvalidOperationException("Incomplete catalog migration.");
        Console.WriteLine($"PUB-01 target={pub.TargetVersion} applied={string.Join(',',pub.AppliedVersions)}");
        if (args.Contains("--catalog-fixtures")) CatalogFixtures.Seed(conn, secret);
        continue;
    }
    P0ReleasePreflight.Check(conn, path, uuid, database, "hwjy_migrate@%");
    var result = executor.Apply(path,"HWJY-G0");
    if (P0ReleasePreflight.Check(conn, path, uuid, database, "hwjy_migrate@%") != "Complete")
        throw new InvalidOperationException("Incomplete platform migration.");
    Console.WriteLine($"{database} target={result.TargetVersion} applied={string.Join(',',result.AppliedVersions)}");
    if (!log)
    {
        using var db = new FreeSqlBuilder().UseConnectionString(DataType.MySql,cs).UseAutoSyncStructure(false).Build();
        var seed = new LocalSeed(secret("admin"));
        await seed.SyncDataAsync(db,new DbConfig {
            SyncDataPath = Path.GetFullPath("src/modules/admin/ZhonTai.Admin.Host/InitData/Admin")
        },new AppConfig());
        if (Scalar("select count(*) from base_user where UserName='admin' and PasswordEncryptType=1 and Enabled=1") != "1")
            throw new Exception("Admin seed");
        Console.WriteLine("admin enabled, PasswordHasher");
        // Controlled browser fixtures belong only to the ephemeral rehearsal.
        if (args.Contains("--fixtures"))
        {
            if (!rehearsal || port != 33307 || !Path.GetFileName(args[1]).StartsWith("hwjyt"))
                throw new InvalidOperationException("Refusing fixtures");
            Check();
            using var tx = conn.BeginTransaction();
            foreach (var (name, id, role) in new[] { ("reader", 726122700000081L, 162605510979653L), ("denied", 726122700000082L, 336557578817605L) })
            {
                var user = new UserEntity { UserName = name };
                using var cmd = new MySqlCommand("""
                    INSERT INTO base_user (Id,UserName,Name,Password,PasswordEncryptType,OrgId,Type,Enabled,IsDeleted)
                    VALUES (@id,@name,@name,@hash,1,189097691009093,1,1,0);
                    INSERT INTO base_user_org(Id,UserId,OrgId,IsManager) VALUES (@id,@id,189097691009093,0);
                    INSERT INTO base_user_role(Id,UserId,RoleId) VALUES (@id,@id,@role);
                    """, conn, tx);
                cmd.Parameters.AddWithValue("@id",id);
                cmd.Parameters.AddWithValue("@role",role);
                cmd.Parameters.AddWithValue("@name",name);
                cmd.Parameters.AddWithValue("@hash",new PasswordHasher<UserEntity>().HashPassword(user,secret(name)));
                cmd.ExecuteNonQuery();
            }
            new MySqlCommand("""
                INSERT INTO base_role_permission(Id,RoleId,PermissionId)
                SELECT 810000000000000+Id,162605510979653,Id FROM base_permission
                WHERE Id IN (161227168497733,161227168763974,726122700000010,726122700000020,726122700000021)
                OR Path='/platform/workbench';
                INSERT INTO base_role_permission(Id,RoleId,PermissionId)
                SELECT 820000000000000+Id,336557578817605,Id FROM base_permission
                WHERE Id=161227168497733 OR Path='/platform/workbench';
                """,conn,tx).ExecuteNonQuery();
            tx.Commit();
        }
    }
    if (args.Contains("--permissions"))
    {
        var role = log ? "log" : "app";
        var runtime = new MySqlConnectionStringBuilder(cs) { UserID = $"hwjy_{role}", Password = secret(role) };
        using var account = new MySqlConnection(runtime.ConnectionString);
        account.Open();
        var table = log ? "base_login_log" : "base_user";
        new MySqlCommand($"select count(*) from {table}",account).ExecuteScalar();
        void Deny(string sql)
        {
            try { new MySqlCommand(sql, account).ExecuteNonQuery(); }
            catch (MySqlException e) when (e.Number is 1044 or 1142) { return; }
            throw new Exception("Excessive grant");
        }
        Deny("CREATE TEMPORARY TABLE hwjy_denied(id int)");
        Deny(log ? "select Id from admincore_host.base_user limit 0" : "select Id from admincore_host_log.base_login_log limit 0");
        Deny("select user from mysql.user limit 0");
        Console.WriteLine($"{role}: scoped read OK, DDL/cross-database/system denied");
    }
    Console.WriteLine($"tables={Scalar("select count(*) from information_schema.tables where table_schema=database()")}");
}
