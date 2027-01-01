using System.Text.Json;
using FreeSql;
using Microsoft.AspNetCore.Identity;
using MySqlConnector;
using ZhonTai.Admin.Core.Configs;
using ZhonTai.Admin.Core.Db;
using ZhonTai.Admin.Domain.User;

const string main = "admincore_host", log = "admincore_host_log", version = "20261229.508";
const string actor = "A05 isolated lab";
string phase = "verify";
var std = Console.Out;
try
{
    if (args.Length != 3 || Environment.GetEnvironmentVariable("HWJY_A05_LAB") != "stocktake-v1"
        || args[0] is not ("Init" or "Verify" or "RejectRollback") || !Guid.TryParse(args[1], out var uuid)
        || !ushort.TryParse(args[2], out var port) || port is < 1024 or 3306 or 33306 or 33307 or 19511 or 19512 or 19513)
        throw new InvalidOperationException();
    var init = args[0] == "Init";
    var creds = JsonSerializer.Deserialize<Dictionary<string, string>>(Console.ReadLine()!);
    string Connect(string database, string role) => new MySqlConnectionStringBuilder {
        Server="127.0.0.1", Port=port, Database=database, UserID="a05_"+role,
        Password=creds[role], SslMode=MySqlSslMode.Required, Pooling=false
    }.ConnectionString;
    var root = Path.GetFullPath("database/mysql");
    var local = Path.Combine(root, "experiments/inventory");
    string manifest = Path.Combine(local, "main.json");
    var migration = P0MigrationManifest.Load(manifest).Forward(local).Single();
    migration.ValidateRollback(local);
    Check(migration.Version == version);
    foreach (var dbName in new[] {log,main})
    {
        string role = dbName == main ? "app" : "log";
        phase = role + "-identity";
        var connection = Connect(dbName, "migrate");
        using var db = new MySqlConnection(connection);
        db.Open();
        string Scalar(string sql) => new MySqlCommand(sql, db).ExecuteScalar()?.ToString();
        int Number(string sql) => int.Parse(Scalar(sql));
        Check(Scalar("select concat(@@server_uuid,'/',database(),'/',current_user())") == $"{uuid}/{dbName}/a05_migrate@%");
        Check(Scalar("select get_lock('a05_lab',10)") == "1");
        phase = role + "-preflight";
        bool channel = Environment.GetEnvironmentVariable("HWJY_CHANNEL_LAB") == "synthetic-v1";
        string release = dbName == main ? Path.GetFullPath(channel ? "database/i01-channel.json" : "database/i01-a05.json") : Path.Combine(root, "dev-log.json");
        string Preflight() => P0ReleasePreflight.Check(db, release, uuid, dbName, "a05_migrate@%");
        var beforeRelease = Preflight();
        Check(beforeRelease == "Complete" || init && beforeRelease == "Empty");
        Console.WriteLine($"{role} preflight={beforeRelease} release={Path.GetFileName(release)}");
        phase = role + "-baseline";
        var path = Path.Combine(root, dbName == main ? (channel ? "g2-main.json" : "dev-main.json") : "dev-log.json");
        var baseline = new P0MigrationExecutor(connection,root);
        if (init) {
            var result = baseline.Apply(path, actor);
            Check(baseline.Apply(path, actor).AlreadyApplied);
            Console.WriteLine($"{role} baseline={result.TargetVersion}, applied={result.AppliedVersions.Count}, repeated=0");
        }
        baseline.Verify(path);
        if (dbName == main)
        {
            phase = "platform-seed";
            if (init)
            {
                using var free = new FreeSqlBuilder().UseConnectionString(DataType.MySql,connection).UseAutoSyncStructure(false).Build();
                // LocalSeed is linked from the existing G0 tool. Never log seed queries or values.
                Console.SetOut(TextWriter.Null);
                try {
                    await new LocalSeed(creds["admin"]).SyncDataAsync(free, new DbConfig {
                        SyncDataPath = Path.GetFullPath("src/modules/admin/ZhonTai.Admin.Host/InitData/Admin")
                    }, new AppConfig());
                } finally { Console.SetOut(std); }
            }
            Check(Number("SELECT COUNT(*) FROM base_user WHERE UserName='admin' AND PasswordEncryptType=1 AND Enabled=1") == 1);
            var exec = new P0MigrationExecutor(connection, local);
            int Tables() => Number("SELECT count(*) FROM information_schema.tables WHERE table_schema=database() AND LEFT(table_name,7)='mkt_st_'");
            int Menus() => Number("SELECT COUNT(*) FROM base_permission WHERE Id BETWEEN 850800000000000001 AND 850800000000000008");
            int Routes() => Number("SELECT count(*) FROM base_api a JOIN base_permission_api b ON a.Id=b.ApiId WHERE a.EnabledLog=1 AND a.EnabledParams=0 AND a.EnabledResult=0 AND a.Enabled=1 AND a.Path LIKE '/api/admin/stocktake/%'");
            int[] Counts() => new[] {"task","source","history","item","receipt"}.Select(t => Number($"SELECT COUNT(*) FROM mkt_st_{t}")).ToArray();
            phase = "stocktake";
            if (init)
            {
                bool fresh = exec.Plan(manifest).PendingVersions.Contains(version);
                if (fresh) Check(Tables()==0 && Menus()==0 && Routes()==0);
                var result = exec.Apply(manifest,actor);
                exec.Verify(manifest);
                if (fresh)
                {
                    phase = "rollback-empty";
                    Check(!result.AlreadyApplied && Tables()==5 && Menus()==8 && Routes()==7 && Counts().All(n=>n==0));
                    exec.Rollback(manifest,version,actor);
                    Check(Tables()==0 && Menus()==0 && Routes()==0 && Number("SELECT COUNT(*) FROM base_user WHERE UserName='admin'")==1);
                    phase = "recover";
                    exec.Recover(manifest,version,actor);
                    exec.Verify(manifest);
                    Check(Counts().All(n=>n==0));
                    Console.WriteLine("20261229.508 empty rollback tables/menus/routes=0/0/0, admin sentinel intact. Recover passed");
                }
                Check(exec.Apply(manifest,actor).AlreadyApplied);
                Console.WriteLine($"20261229.508 applied={result.AppliedVersions.Count}, repeated=0");
            }
            phase = "verify-scope";
            exec.Verify(manifest);
            Check(Tables()==5 && Menus()==8 && Routes()==7);
            if (args[0]=="RejectRollback")
            {
                phase = "reject-nonempty";
                var before=Counts();
                Check(before[0]>0 && before[2]>0 && before[4]>0);
                bool refused=false;
                try { exec.Rollback(manifest,version,actor); }
                catch (MySqlException ex) when (ex.Number==3819 && ex.Message.Contains("ck_a05_empty")) { refused=true; }
                Check(refused && Tables()==5 && Menus()==8 && Routes()==7 && Counts().SequenceEqual(before));
                exec.Verify(manifest);
                Console.WriteLine("Nonempty rollback rejected by ck_a05_empty (3819). Schema, release history, routes and row counts retained");
            }
            phase="accounts";
            if (init) SeedAccounts(db,creds);
            if (channel)
            {
                phase = "channel";
                var trial = new P0MigrationExecutor(connection, Path.GetFullPath("database"));
                const string revision = "20261231.701";
                if (init && trial.Plan(release).PendingVersions.Contains(revision))
                {
                    trial.Apply(release,actor);
                    trial.Verify(release);
                    trial.Rollback(release,revision,actor);
                    Check(Number("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=database() AND LEFT(table_name,7)='mkt_ch_'")==0);
                    trial.Recover(release,revision,actor);
                    Check(trial.Apply(release,actor).AlreadyApplied);
                    Console.WriteLine("channel applied, empty rollback, recovered, repeated=0");
                }
                trial.Verify(release);
                Check(Number("SELECT COUNT(*) FROM base_api WHERE Path LIKE '/api/admin/channel/%' AND EnabledParams=0 AND EnabledResult=0 AND EnabledLog=1")==7);
            }
            Check(Number("SELECT COUNT(*) FROM base_user WHERE Id BETWEEN 850803000000000001 AND 850803000000000008 AND PasswordEncryptType=1")==8);
            Console.WriteLine($"A05 tables=5 menus=8 routes=7 log flags 1/0/0 users=8 counts(task/source/history/item/receipt)={string.Join('/',Counts())}");
        }
        phase=role+"-grants";
        Check(Preflight() == "Complete");
        Console.WriteLine($"{role} preflight=Complete");
        using var run = new MySqlConnection(Connect(dbName,role));
        run.Open();
        Check(new MySqlCommand("SELECT concat(@@server_uuid,'/',database(),'/',current_user())",run).ExecuteScalar()?.ToString()==$"{uuid}/{dbName}/a05_{role}@%");
        new MySqlCommand(dbName==main ? "SELECT Id FROM base_user LIMIT 0" : "SELECT Id FROM base_login_log LIMIT 0",run).ExecuteScalar();
        foreach (var sql in new[] {
            "CREATE TEMPORARY TABLE a05_denied(i int)", "SELECT user FROM mysql.user LIMIT 0",
            dbName == main ? $"SELECT Id FROM {log}.base_login_log LIMIT 0" : $"SELECT Id FROM {main}.base_user LIMIT 0"
        }) {
            try { new MySqlCommand(sql,run).ExecuteNonQuery(); }
            catch (MySqlException e) when (e.Number is 1044 or 1142) { continue; }
            throw new InvalidOperationException();
        }
        Console.WriteLine($"{role}: TLS, SQL UUID, current_user, database verified. Temporary DDL, system and cross-database denied. Tables={Number("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=database()")}");
        if (!init)
        {
            string[] appendOnly = dbName == main ? ["mkt_st_history", "mkt_st_receipt", "mkt_st_item"] :
                ["base_login_log", "base_operation_log"];
            if (channel && dbName==main)
            {
                appendOnly=[..appendOnly,"mkt_ch_event","mkt_ch_fact","pub_inbox"];
                Check(Number("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=database() AND LEFT(table_name,7)='mkt_ch_'")==4);
                using var grants=new MySqlCommand("SELECT COUNT(*) FROM information_schema.table_privileges WHERE table_schema=database() AND privilege_type='INSERT' AND table_name IN ('mkt_ch_party','mkt_ch_event','mkt_ch_item','mkt_ch_fact','pub_inbox','pub_outbox')",run);
                Check(Convert.ToInt32(grants.ExecuteScalar())==6);
            }
            foreach (var table in appendOnly)
            {
                var column = table.StartsWith("mkt_ch_", StringComparison.Ordinal) ? "TaskId" : table.StartsWith("mkt_st_", StringComparison.Ordinal) ? "TaskId" : "Id";
                foreach (var sql in new[] { $"UPDATE {table} SET {column}={column} WHERE FALSE", $"DELETE FROM {table} WHERE FALSE" })
                {
                    try { new MySqlCommand(sql, run).ExecuteNonQuery(); }
                    catch (MySqlException e) when (e.Number is 1142 or 1143) { continue; }
                    throw new InvalidOperationException();
                }
            }
            Console.WriteLine($"{role}: append-only tests denied {appendOnly.Length * 2} UPDATE/DELETE attempts");
        }
    }
    return 0;
}
catch (Exception ex)
{
    Console.SetOut(std);
    Console.WriteLine($"FAILED {phase}, {ex.GetType().Name}, SQL code {(ex as MySqlException)?.Number}");
    return 1;
}

static void Check(bool ok)
{
    if (!ok) throw new InvalidDataException();
}

static void SeedAccounts(MySqlConnection db, Dictionary<string,string> creds)
{
    const long org=850802000000000001, userBase=850803000000000001, roleBase=850804000000000001;
    string[] names=["owner","delegate","expired","finance","region","warehouse","sales","other"];
    string[] titles=["责任人","受托人","过期受托人","财务核差","区域复核","仓库录入","业务辅助","乙方责任人"];
    int[][] permissions=[[5,6,7,8],[6],[6],[7],[7,8],[6],[6],[5,6,7,8]];
    using var tx=db.BeginTransaction();
    var existing=new MySqlCommand("SELECT COUNT(*) FROM base_user WHERE Id BETWEEN 850803000000000001 AND 850803000000000008",db,tx);
    if (Convert.ToInt32(existing.ExecuteScalar())==8)
    {
        // Never restore a revoked role or disabled account during repeated initialization.
        for (int i=0;i<names.Length;i++)
        {
            using var check=new MySqlCommand("SELECT UserName FROM base_user WHERE Id=@id",db,tx);
            check.Parameters.AddWithValue("@id",userBase+i);
            Check((string)check.ExecuteScalar()==names[i]);
        }
        tx.Commit();
        return;
    }
    new MySqlCommand("""
        INSERT INTO base_org(Id,TenantId,ParentId,Name,Code,MemberCount,Enabled,Sort,IsDeleted) VALUES
          (850802000000000001,0,0,'甲组织（样本）','A05-A',7,1,1,0),
          (850802000000000002,0,0,'乙组织（样本）','A05-B',1,1,2,0);
        """,db,tx).ExecuteNonQuery();
    for (int i=0;i<names.Length;i++)
    {
        var name=names[i];
        using var cmd=new MySqlCommand("""
            INSERT INTO base_user(Id,TenantId,UserName,Name,Avatar,Password,PasswordEncryptType,OrgId,Type,Enabled,IsDeleted)
            VALUES(@id,0,@name,@title,'/g1-local-avatar.svg',@hash,1,@org,1,1,0);
            INSERT INTO base_user_org(Id,UserId,OrgId,IsManager) VALUES(@id,@id,@org,0);
            INSERT INTO base_role(Id,TenantId,ParentId,Name,Code,Type,DataScope,Hidden,Sort,IsDeleted)
            VALUES(@role,0,0,@title,CONCAT('A05-',@name),2,3,0,1,0);
            INSERT INTO base_user_role(Id,UserId,RoleId) VALUES(@id,@id,@role);
            """,db,tx);
        cmd.Parameters.AddWithValue("@name",name);
        cmd.Parameters.AddWithValue("@title","盘点"+titles[i]);
        cmd.Parameters.AddWithValue("@hash",new PasswordHasher<UserEntity>().HashPassword(new UserEntity{UserName=name},creds[name]));
        cmd.Parameters.AddWithValue("@org",org+(name=="other"?1:0));
        cmd.Parameters.AddWithValue("@id",userBase+i);
        cmd.Parameters.AddWithValue("@role",roleBase+i);
        cmd.ExecuteNonQuery();
        string extras=string.Join(',',permissions[i].Select(n=>850800000000000000+n));
        using var grants=new MySqlCommand($"""
            INSERT INTO base_role_permission(Id,RoleId,PermissionId)
            SELECT @start+ROW_NUMBER() OVER(ORDER BY Id),@role,Id FROM base_permission
            WHERE Id IN (161227168497733,161227168763974,{extras}) OR Path='/platform/workbench'
            OR Id BETWEEN 850800000000000001 AND 850800000000000004
            """,db,tx);
        grants.Parameters.AddWithValue("@start",850805000000000000+100*i);
        grants.Parameters.AddWithValue("@role",roleBase+i);
        Check(grants.ExecuteNonQuery()>=6+permissions[i].Length);
    }
    tx.Commit();
}
