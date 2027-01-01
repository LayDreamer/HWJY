using HWJY.Collector.Core;
using FreeSql;
using HWJY.Collector.Local;
using HWJY.Collector.Nanda;
using Microsoft.AspNetCore.Identity;
using MySqlConnector;
using ZhonTai.Admin.Core.Configs;
using ZhonTai.Admin.Core.Db;
using ZhonTai.Admin.Domain.User;

internal sealed class Bootstrap(LocalTarget env)
{
    private readonly RuntimeSettings cfg = env.Settings;
    private const string Migration = "g1_migrate";
    private static readonly string Root = Path.GetFullPath("database/mysql");
    private static readonly string Local = Path.Combine(Root, "experiments/collection/access");

    public async Task Initialize()
    {
        using var main = env.Open(cfg.Main, Migration);
        using var log = env.Open(cfg.Log, Migration);
        using var ods = env.Open(cfg.Ods, Migration);
        Apply(cfg.Log, Root, "dev-log");
        Apply(cfg.Main, Root, "dev-main");
        using var app = new FreeSqlBuilder().UseConnectionString(DataType.MySql, env.Connection(cfg.Main, Migration)).UseAutoSyncStructure(false).Build();
        var seed = new LocalSeed(env.Secret("admin"));
        await seed.SyncDataAsync(app, new DbConfig { SyncDataPath = Path.GetFullPath("src/modules/admin/ZhonTai.Admin.Host/InitData/Admin") }, new AppConfig());
        Apply(cfg.Main, Local, "main", main);
        Apply(cfg.Ods, Local, "ods", ods);
        Users(main,cfg.Org,env.Secret);
        await Register(env,ods);
        Check(ods, "SELECT COUNT(*) FROM int_source_object WHERE enabled=1", cfg.Sources.Sum(x => x.Objects.Length));
        Check(ods, "SELECT COUNT(*) FROM information_schema.routines WHERE routine_schema=database()", 7);
        Check(main, "SELECT COUNT(*) FROM base_api WHERE Path LIKE '/api/admin/nanda/%' AND Enabled=1", 12);
        Check(main, "SELECT COUNT(*) FROM base_user WHERE UserName IN ('operator','reviewer','reader','foreignorg') AND Enabled=1", 4);
        Console.WriteLine("G1 registration, procedures, API grants and local users verified");
    }
    private void Apply(string db, string root, string name, MySqlConnection? test = null)
    {
        var executor = new P0MigrationExecutor(env.Connection(db, Migration), root);
        string file = Path.Combine(root, name + ".json");
        if (env.IsLab && test != null && name != "main.v2") CheckInitialMigration(executor, test, file, name);
        if (name == "main" && test != null)
        {
            if (env.IsLab && executor.Plan(file).PendingVersions.Contains("20261227.106"))
                Apply(db, root, "main.v2", test);
            const string trace = "SELECT COUNT(*) FROM base_api WHERE Id=726122800000208 AND Path='/api/admin/nanda/trace' AND HttpMethods=";
            var upgrade = executor.Apply(file, "G1-02 R2");
            executor.Verify(file);
            Check(test, trace + "'POST'", 1);
            if (env.IsLab && !upgrade.AlreadyApplied)
            {
                var before = Ledger(test);
                executor.Rollback(file, upgrade.TargetVersion, "G1-02 Lab trace rollback");
                Check(test, trace + "'GET'", 1);
                if (before != Ledger(test)) throw new InvalidDataException("G1.Rollback");
                executor.Recover(file, upgrade.TargetVersion, "G1-02 Lab trace recovery");
                executor.Verify(file);
                Check(test, trace + "'POST'", 1);
                if (before != Ledger(test)) throw new InvalidDataException("G1.Recovery");
                Console.WriteLine($"T60 main {upgrade.TargetVersion} POST/GET/POST preserved {before}");
            }
            return;
        }
        var result = executor.Apply(file, "G1-02");
        executor.Verify(file);
        Console.WriteLine($"{name} verified, applied=[{string.Join(',', result.AppliedVersions)}]");
        if (test == null) return;
        bool isMain = name.StartsWith("main");
        string index = isMain ? "ix_g1_applied_round" : "ix_g1_work_round";
        string indexQuery = $"SELECT COUNT(*) FROM information_schema.statistics WHERE table_schema=database() AND index_name='{index}'";
        Check(test, indexQuery, 2);
        if (!env.IsLab || result.AlreadyApplied) return;
        // The second release contains only a non-unique index and a scope check. No data is dropped.
        string ledger = isMain ? "std_projection_applied" : "int_projection_work";
        string countQuery = $"SELECT COUNT(*) FROM {ledger}";
        int kept = Convert.ToInt32(new MySqlCommand(countQuery, test).ExecuteScalar());
        executor.Rollback(file, result.TargetVersion, "G1-02 Lab index rollback");
        Check(test, indexQuery, 0);
        Check(test, countQuery, kept);
        executor.Recover(file, result.TargetVersion, "G1-02 Lab index recovery");
        executor.Verify(file);
        Check(test, indexQuery, 2);
        Check(test, countQuery, kept);
        Console.WriteLine($"T60 {name} {result.TargetVersion} index rollback/recover verified, {ledger} retained={kept}");
    }
    // P0 blocks additional changes if ANY row is RolledBack. Recover the initial artifact
    // before applying the second migration, and only ever roll back a newly created, empty Lab.
    private static void CheckInitialMigration(P0MigrationExecutor executor, MySqlConnection test, string file, string name)
    {
        var baseline = Path.Combine(Local, name + ".initial.json");
        var first = P0MigrationManifest.Load(baseline).Forward(Local).Single();
        var all = P0MigrationManifest.Load(file).Forward(Local);
        if (System.Text.Json.JsonSerializer.Serialize(first) != System.Text.Json.JsonSerializer.Serialize(all[0]))
            throw new InvalidDataException("G1.InitialManifest");
        first.ValidateRollback(Local);
        var plan = executor.Plan(file);
        if (plan.HistoryExists && !plan.PendingVersions.Contains(first.Version)) return;
        if (plan.HistoryExists && plan.PendingVersions.Count != all.Count) throw new InvalidOperationException("G1.PartialHistory");
        var created = executor.Apply(baseline, "G1-02 Lab initial");
        if (created.AlreadyApplied) return;
        bool isMain = name.StartsWith("main");
        string[] tables = isMain ? ["mdm_product", "mdm_product_mapping", "mdm_mapping_revision", "std_projection_applied", "dq_issue"] :
            ["int_run", "ods_stage", "ods_observation", "int_source_object", "int_projection_work", "ods_batch"];
        foreach (string table in tables) Check(test, $"SELECT COUNT(*) FROM {table}", 0);
        Check(test, isMain ? "SELECT COUNT(*) FROM pub_worker_lease WHERE fencing_token<>0" : "SELECT COUNT(*) FROM int_checkpoint WHERE fencing_token<>0", 0);
        var sentinel = isMain ? "SELECT COUNT(*) FROM base_user WHERE UserName='admin'" : "SELECT COUNT(*) FROM p0_schema_migration";
        Check(test, sentinel, 1);
        executor.Rollback(baseline, first.Version, "G1-02 first empty Lab");
        Check(test, $"SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=database() AND table_name IN ('{string.Join("','", tables)}')", 0);
        Check(test, sentinel, 1);
        executor.Recover(baseline, first.Version, "G1-02 first empty Lab");
        executor.Verify(baseline);
        foreach (string table in tables) Check(test, $"SELECT COUNT(*) FROM {table}", 0);
        Check(test, sentinel, 1);
        Console.WriteLine($"T60 {name} {first.Version} empty rollback, sentinel and recover OK");
    }
    private static string Ledger(MySqlConnection db) => string.Join("/", new[]
    {
        "mdm_product", "mdm_mapping_revision", "mdm_product_mapping", "dq_issue", "std_projection_applied"
    }.Select(table => new MySqlCommand($"SELECT COUNT(*) FROM {table}", db).ExecuteScalar()).Append(
        new MySqlCommand("SELECT COUNT(*) FROM information_schema.statistics WHERE table_schema=database()", db).ExecuteScalar()));

    private static void Check(MySqlConnection db, string sql, int expected)
    {
        using var cmd = new MySqlCommand(sql, db);
        if (Convert.ToInt32(cmd.ExecuteScalar()) != expected) throw new InvalidDataException("G1.Bootstrap");
    }
    internal static void Users(MySqlConnection db,long org,Func<string,string> secret)
    {
        using var tx = db.BeginTransaction();
        foreach (var (name, id) in new[] { ("operator", 726122800002001L), ("reviewer", 726122800002002L), ("reader", 726122800002003L), ("foreignorg", 726122800002004L) })
        {
            using var existing = new MySqlCommand("SELECT UserName FROM base_user WHERE Id=@id FOR UPDATE", db, tx);
            existing.Parameters.AddWithValue("@id", id);
            if (existing.ExecuteScalar() is string current)
            {
                if (current != name) throw new InvalidOperationException("G1.LocalUserMismatch");
                // Reinitialization must never undo a role revocation.
                using var avatar = new MySqlCommand("UPDATE base_user SET Avatar='/g1-local-avatar.svg' WHERE Id=@id AND COALESCE(Avatar,'')=''", db, tx);
                avatar.Parameters.AddWithValue("@id", id);
                avatar.ExecuteNonQuery();
                continue;
            }
            using var cmd = new MySqlCommand("""
              INSERT INTO base_user(Id,UserName,Name,Avatar,Password,PasswordEncryptType,OrgId,Type,Enabled,IsDeleted)
              SELECT @id,@name,@name,'/g1-local-avatar.svg',@hash,1,@org,1,1,0 WHERE NOT EXISTS(SELECT 1 FROM base_user WHERE Id=@id);
              INSERT INTO base_user_org(Id,UserId,OrgId,IsManager)
              SELECT @id,@id,@org,0 WHERE NOT EXISTS(SELECT 1 FROM base_user_org WHERE Id=@id);
              INSERT INTO base_user_role(Id,UserId,RoleId)
              SELECT @id,@id,@role WHERE NOT EXISTS(SELECT 1 FROM base_user_role WHERE Id=@id)
              """, db, tx);
            cmd.Parameters.AddWithValue("@name", name);
            cmd.Parameters.AddWithValue("@hash", new PasswordHasher<UserEntity>().HashPassword(new UserEntity { UserName = name }, secret(name)));
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@org", name == "foreignorg" ? 726122800001002L : org);
            cmd.Parameters.AddWithValue("@role", name == "reader" ? 726122800001004L : 726122800001003L);
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }
    public async Task Upgrade()
    {
        if (!env.Extended) throw new InvalidOperationException("G1.Disabled");
        using var main = env.Open(cfg.Main, Migration);
        using var ods = env.Open(cfg.Ods, Migration);
        foreach (var (db,name,conn) in new[]{(cfg.Ods,"ods",ods),(cfg.Main,"main",main)})
        {
            var exec = new P0MigrationExecutor(env.Connection(db, Migration), Local);
            var file = Path.Combine(Local, name + ".v3.json");
            string count = name=="ods" ? "SELECT COUNT(*) FROM int_run" : "SELECT COUNT(*) FROM std_projection_applied";
            var previous = Convert.ToInt32(new MySqlCommand(count,conn).ExecuteScalar());
            if (Convert.ToInt32(new MySqlCommand("SELECT COUNT(*) FROM p0_schema_migration WHERE Version IN ('20261228.110','20261228.111')",conn).ExecuteScalar())>0)
            {
                continue;
            }
            if (name=="main" && Convert.ToInt32(new MySqlCommand("SELECT COUNT(*) FROM p0_schema_migration WHERE Version='20261228.109'",conn).ExecuteScalar())==0)
                Check(conn,"SELECT COUNT(*) FROM base_permission WHERE Id BETWEEN 726122900000020 AND 726122900000110",0);
            var result = exec.Apply(file, "G1-03 sandbox");
            exec.Verify(file);
            if (!result.AlreadyApplied)
            {
                exec.Rollback(file,result.TargetVersion,"G1-03 empty extension");
                Check(conn,count,previous);
                exec.Recover(file,result.TargetVersion,"G1-03 recovery");
                exec.Verify(file);
                Check(conn,count,previous);
                Console.WriteLine($"{name} {result.TargetVersion} verified rollback/recover retained={previous}");
            }
        }
        foreach (var (db,name) in new[]{(cfg.Ods,"ods"),(cfg.Main,"main")})
        {
            var exec = new P0MigrationExecutor(env.Connection(db,Migration),Local);
            var file = Path.Combine(Local,name=="ods"?"ods.v6.json":"main.v7.json");
            exec.Apply(file,"G103 R2");
            exec.Verify(file);
        }
        foreach (var source in cfg.Sources.Where(x=>x.Objects.All(o=>o.Columns!=null)))
        {
            var p=RuntimeProfile(source.Alias,true);
            using var db=new HWJY.Data.Sql(env.Open(cfg.Main,Migration));
            if(db.Number("SELECT enabled FROM int_nd_policy WHERE alias_name=@p0",p.Alias)==0) continue;
            var rev=HWJY.Data.SourcePolicy.Revision(db,p,cfg.Org);
            var roster=HWJY.Data.SourcePolicy.Resolve(db,env,p,rev);
            await Register(env,ods,roster.Bind(env,p,rev),roster,
                db.Number("SELECT minimum_version FROM int_nd_policy WHERE alias_name=@p0",p.Alias),rev);
        }
    }

    public HWJY.Collector.Core.SourceProfile RuntimeProfile(string alias,bool upgrading=false)
    {
        var p = cfg.Sources.Where(x=>x.Objects.All(o=>o.Columns!=null)).Single(x => x.Alias == alias);
        using var db = env.Open(cfg.Main, upgrading ? Migration : "g1_query");
        using var cmd = new MySqlCommand("SELECT page_size,timeout_sec,retries,version_no FROM int_nd_setting WHERE alias_name=@alias", db);
        cmd.Parameters.AddWithValue("@alias",alias);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) throw new InvalidDataException("G1.Profile");
        return p with {Page=r.GetInt32(0), Timeout=r.GetInt32(1), Retries=r.GetInt32(2), ProfileVersion=r.GetInt32(3)};
    }

    internal static async Task RegisterApproved(ICollectionRuntime env,MySqlConnection target)
    {
        using var policy=new HWJY.Data.Sql(env.Open(env.Settings.Main,"g1_query"));
        foreach(var p in env.Settings.Sources)
        {
            var rev=HWJY.Data.SourcePolicy.Revision(policy,p,env.Settings.Org);
            var keys=HWJY.Data.SourcePolicy.Resolve(policy,env,p,rev);
            await Register(env,target,keys.Bind(env,p,rev),keys,revision:rev);
        }
    }

    internal static async Task Register(ICollectionRuntime env,MySqlConnection ods, HWJY.Collector.Core.SourceProfile? selected = null,IReadRoster? approved=null,long minimum=0,int revision=1)
    {
        foreach (var source in selected == null ? env.Settings.Sources : new[] {selected})
        {
            var inputs = new List<(long Id, string Name, string Digest, string Config, int Count)>();
            if(env.Local)
            {
                await using var reader=(NandaSnapshot)await NandaSnapshot.Open(env.Reader(source),source,default,approved??env.Roster);
                foreach(var table in source.Objects)
                {
                    var (schema,count)=await reader.Inspect(table,default);
                    inputs.Add((table.Id,table.Name,schema,reader.Configuration(table),count));
                }
                await reader.Verify(default);
            }
            else
            {
                var keys=approved as ApprovedKeys??throw new InvalidDataException("G1.Scope");
                var rows=await SourceCheck.Inspect(env,source,keys,revision,"register",default);
                using var main=new HWJY.Data.Sql(env.Open(env.Settings.Main,"g1_query"));
                if(HWJY.Data.SourcePolicy.Resolve(main,env,source,revision).Bind(env,source,revision).Fingerprint!=source.Fingerprint ||
                   main.Number("SELECT COUNT(*) FROM int_nd_setting WHERE alias_name=@p0 AND enabled=1 AND version_no=@p1",source.Alias,source.ProfileVersion)!=1)
                    throw new InvalidDataException("G1.StaleProof");
                foreach(var (table,row) in source.Objects.Zip(rows))
                    inputs.Add((table.Id,table.Name,row.Schema,NandaSnapshot.Configuration(source,table),row.Count));
            }
            using var tx = ods.BeginTransaction();
            foreach (var value in inputs)
            {
                using var cmd = new MySqlCommand("""
                    UPDATE int_source_object s SET profile_ref=@hash,profile_ver=@ver,profile=@profile,schema_digest=@schema
                    WHERE id=@id AND source_instance_id=@instance AND database_name=@db AND object_name=@name AND agent=@agent
                    AND scope_key=@scope AND profile_ver<@ver AND @managed AND NOT EXISTS
                     (SELECT 1 FROM int_run WHERE source_object_id=@id AND state IN ('Queued','Running') AND profile_ver>=@minimum);
                    INSERT INTO int_source_object (id,source_instance_id,database_name,object_name,scope_key,agent,projector_id,profile_ref,
                       approval_ref,profile_ver,schema_digest,profile,enabled)
                    SELECT @id,@instance,@db,@name,@scope,@agent,@alias,@hash,@approval,@ver,@schema,@profile,1
                    WHERE NOT EXISTS(SELECT 1 FROM int_source_object WHERE id=@id);
                    INSERT INTO int_checkpoint(source_object_id,scope_key) SELECT @id,@scope
                    WHERE NOT EXISTS(SELECT 1 FROM int_checkpoint WHERE source_object_id=@id AND scope_key=@scope);
                    SELECT COUNT(*) FROM int_source_object WHERE id=@id AND source_instance_id=@instance AND database_name=@db
                       AND object_name=@name AND agent=@agent AND scope_key=@scope AND schema_digest=@schema AND profile_ref=@hash
                       AND profile_ver=@ver AND profile=CAST(@profile AS JSON) AND enabled=1;
                    """, ods, tx);
                cmd.Parameters.AddWithValue("@id", value.Id);
                cmd.Parameters.AddWithValue("@approval",env is ConfiguredRuntime configured?configured.Approval:
                    source.Objects.All(o=>o.Columns!=null)?"G1-03/synthetic":"G1-02/local-only");
                cmd.Parameters.AddWithValue("@minimum",minimum);
                cmd.Parameters.AddWithValue("@managed", source.Objects.All(o=>o.Columns!=null));
                cmd.Parameters.AddWithValue("@instance", source.Instance);
                cmd.Parameters.AddWithValue("@db", source.Database);
                cmd.Parameters.AddWithValue("@name", value.Name);
                cmd.Parameters.AddWithValue("@scope", source.Company.ToString());
                cmd.Parameters.AddWithValue("@agent", $"g1_{source.Alias}_agent");
                cmd.Parameters.AddWithValue("@alias", source.Alias);
                cmd.Parameters.AddWithValue("@hash", source.Fingerprint);
                cmd.Parameters.AddWithValue("@ver", source.ProfileVersion);
                cmd.Parameters.AddWithValue("@schema", value.Digest);
                cmd.Parameters.AddWithValue("@profile", value.Config);
                if (Convert.ToInt32(cmd.ExecuteScalar()) != 1) throw new InvalidDataException("G1.RegistrationDrift");
                Console.WriteLine($"Verified {source.Instance}/{value.Name} rows={value.Count} schema={value.Digest[..12]}");
            }
            tx.Commit();
        }
    }
}
