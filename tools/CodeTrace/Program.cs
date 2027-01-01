using FreeSql;
using Microsoft.AspNetCore.Identity;
using MySqlConnector;
using ZhonTai.Admin.Core.Configs;
using ZhonTai.Admin.Core.Db;
using ZhonTai.Admin.Domain.User;

if (args.Length != 4 || !Guid.TryParse(args[0], out var uuid) ||
    !uint.TryParse(args[1], out var port) || port is < 38000 or > 41999 ||
    !System.Text.RegularExpressions.Regex.IsMatch(args[2], "^ct[a-f0-9]{32}$") ||
    args[3] is not ("init" or "empty" or "refuse" or "verify")) throw new InvalidOperationException("CT.Target");
var keys = Path.GetFullPath("../Lab/" + args[2]);
string Secret(string key) => File.ReadAllText(Path.Combine(keys, key)).Trim();
var manifestRoot = Path.GetFullPath("database");
var manifest = Path.Combine(manifestRoot, "i01-a03.json");
const string version = "20261229.303";
foreach (var target in new[] { "ct_main", "ct_log" })
{
    var cs = new MySqlConnectionStringBuilder { Server="127.0.0.1", Port=port, Database=target, UserID="ct_migrate",
        Password=Secret("migrate"), Pooling=false, SslMode=MySqlSslMode.Required }.ConnectionString;
    using var db = new MySqlConnection(cs);
    db.Open();
    string Scalar(string sql) => new MySqlCommand(sql,db).ExecuteScalar()?.ToString();
    if (Scalar("SELECT CONCAT(@@server_uuid,'/',@@port,'/',DATABASE(),'/',CURRENT_USER(),'/',@@lower_case_table_names)") !=
        $"{uuid}/{port}/{target}/ct_migrate@%/1" || Scalar("SELECT GET_LOCK('ct_lab',10)") != "1")
        throw new InvalidOperationException("CT.Identity");
    string Preflight() => P0ReleasePreflight.Check(db, target == "ct_main" ? manifest :
        Path.Combine(manifestRoot, "mysql/dev-log.json"), uuid, target, "ct_migrate@%");
    var state = Preflight();
    if (state != "Complete" && args[3] != "init") throw new InvalidOperationException("CT.Incomplete");
    Console.WriteLine($"{target} preflight={state}");
    var executor = new P0MigrationExecutor(cs,manifestRoot);
    if (target == "ct_log")
    {
        var log = new P0MigrationExecutor(cs, Path.Combine(manifestRoot,"mysql"));
        var file = Path.Combine(manifestRoot,"mysql/dev-log.json");
        if (args[3]=="init") Console.WriteLine($"log applied={log.Apply(file,"A03").AppliedVersions.Count()}");
        log.Verify(file);
        if (Preflight() != "Complete") throw new InvalidOperationException("CT.Log");
        continue;
    }
    if (args[3]=="init")
    {
        Console.WriteLine($"main applied={executor.Apply(manifest,"A03").AppliedVersions.Count()}");
        if (Scalar("SELECT COUNT(*) FROM base_user")=="0")
        {
            using var orm = new FreeSqlBuilder().UseConnectionString(DataType.MySql,cs).UseAutoSyncStructure(false).Build();
            await new LocalSeed(Secret("admin")).SyncDataAsync(orm,new DbConfig {
                SyncDataPath=Path.GetFullPath("src/modules/admin/ZhonTai.Admin.Host/InitData/Admin") }, new AppConfig());
        }
        if (Scalar("SELECT COUNT(*) FROM base_role WHERE Id=73031011")=="0")
        {
            using var tx = db.BeginTransaction();
            var sql = File.ReadAllText(Path.Combine(manifestRoot,"mysql/experiments/traceability/lab.sql"));
            new MySqlCommand(sql,db,tx).ExecuteNonQuery();
            long id = 73031400;
            foreach (var name in new[]{"ctalpha","ctbeta","ctgamma","ctreader","ctother"})
            {
                var user = new UserEntity { UserName = name };
                using var command = new MySqlCommand("""
                    INSERT INTO base_user(Id,UserName,Name,Avatar,Password,PasswordEncryptType,OrgId,Type,Enabled,IsDeleted)
                    VALUES(@id,@name,'本机验收','/g1-local-avatar.svg',@hash,1,@org,1,1,0);
                    INSERT INTO base_user_role(Id,UserId,RoleId) VALUES(@id,@id,@role);
                    INSERT INTO base_user_org(Id,UserId,OrgId,IsManager) VALUES(@id,@id,@org,0);
                    """,db,tx);
                command.Parameters.AddWithValue("@id",++id);
                command.Parameters.AddWithValue("@org",name=="ctother"?73031002:73031001);
                command.Parameters.AddWithValue("@role",name=="ctreader"?73031012:73031011);
                command.Parameters.AddWithValue("@name",name);
                command.Parameters.AddWithValue("@hash",new PasswordHasher<UserEntity>().HashPassword(user,Secret(name)));
                command.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }
    if (args[3]=="empty")
    {
        executor.Rollback(manifest,version,"A03");
        if (Scalar("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name IN ('mkt_ct_case','mkt_ct_event','mkt_ct_receipt')")!="0")
            throw new InvalidOperationException("CT.Rollback");
        executor.Recover(manifest,version,"A03");
        Console.WriteLine("empty rollback: 0 tables, recover succeeded");
    }
    if (args[3]=="refuse")
    {
        var before=Scalar("SELECT COUNT(*) FROM mkt_ct_event");
        if (before=="0") throw new InvalidOperationException("CT.NoData");
        try { executor.Rollback(manifest,version,"A03"); throw new InvalidOperationException("CT.UnsafeRollback"); }
        catch (MySqlException e) when (e.Number==3819) { Console.WriteLine("nonempty rollback rejected 3819"); }
        if (Scalar("SELECT COUNT(*) FROM mkt_ct_event")!=before) throw new InvalidOperationException("CT.Ledger");
    }
    executor.Verify(manifest);
    if (Preflight() != "Complete") throw new InvalidOperationException("CT.History");
    Console.WriteLine("verified tables/users/cases/events/receipts = " + Scalar("""
        SELECT CONCAT_WS('/',(SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE()),
         (SELECT COUNT(*) FROM base_user WHERE Id BETWEEN 73031401 AND 73031405),
         (SELECT COUNT(*) FROM mkt_ct_case),(SELECT COUNT(*) FROM mkt_ct_event),(SELECT COUNT(*) FROM mkt_ct_receipt))
        """));
}
