// Disposable fixture only. The operational executable has no install command.
using FreeSql;
using HWJY.Collector.Core;
using MySqlConnector;
using ZhonTai.Admin.Core.Configs;
using ZhonTai.Admin.Core.Db;

static string Required(string key)=>Environment.GetEnvironmentVariable(key)??throw new InvalidDataException();
var rt=ConfiguredRuntime.Load();
var cfg=rt.Settings;
var raw=System.Text.Json.JsonSerializer.Deserialize<RuntimeProfile>(File.ReadAllText(Required("HWJY_FORMAL_PROFILE")),
    new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
if(rt.Approval!="TLS-REHEARSAL" || raw.Connections.Any(b=>b.Host!="127.0.0.1") ||
   cfg.Main!="hw_main" || cfg.Ods!="hw_ods" || cfg.Log!="hw_log" || cfg.Org!=726122800001001L)
    throw new InvalidDataException();
var root=Path.GetFullPath("database/mysql");
var local=Path.Combine(root,"experiments/collection/access");
string Admin(string db)
{
    var cs=new MySqlConnectionStringBuilder(db==cfg.Ods?rt.Connection(db,"g1_ods_query"):rt.Connection(cfg.Main,"g1_query")){
        Database=db,UserID="root",Password=Required("MYSQL_PWD"),AllowUserVariables=true
    };
    return cs.ConnectionString;
}
if(args is ["register"])
{
    using var target=new MySqlConnection(Admin(cfg.Ods));
    target.Open();
    if(new MySqlCommand("SELECT @@server_uuid",target).ExecuteScalar()?.ToString()!=Required("PROOF_ODS_UUID") ||
        Convert.ToInt64(new MySqlCommand("SELECT COUNT(*) FROM int_source_object",target).ExecuteScalar())!=0)
        throw new InvalidOperationException("Unexpected registration target");
    await Bootstrap.RegisterApproved(rt,target);
    Console.WriteLine("Independent registration, approved roster, no center source credentials PASS");
    return;
}
using var main=new MySqlConnection(Admin(cfg.Main));
main.Open();
if(new MySqlCommand("SELECT @@server_uuid",main).ExecuteScalar()?.ToString()!=Required("PROOF_UUID") ||
   Convert.ToInt64(new MySqlCommand("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema IN ('hw_main','hw_ods','hw_log')",main).ExecuteScalar())!=0)
    throw new InvalidOperationException("Fixture must be fresh");
using var ods=new MySqlConnection(Admin(cfg.Ods));
ods.Open();
var odsUuid=Environment.GetEnvironmentVariable("PROOF_ODS_UUID")??Required("PROOF_UUID");
if(new MySqlCommand("SELECT @@server_uuid",ods).ExecuteScalar()?.ToString()!=odsUuid ||
   Convert.ToInt64(new MySqlCommand("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='hw_ods'",ods).ExecuteScalar())!=0)
    throw new InvalidOperationException("Unexpected ODS fixture");
void Apply(string db,string folder,string name)
{
    var release=new P0MigrationExecutor(Admin(db),folder);
    var file=Path.Combine(folder,name+".json");
    release.Apply(file,"TLS fixture");
    release.Verify(file);
    if(!release.Apply(file,"TLS fixture").AlreadyApplied) throw new InvalidDataException();
}
Apply(cfg.Log,root,"dev-log");
Apply(cfg.Main,root,"dev-main");
using var app=new FreeSqlBuilder().UseConnectionString(DataType.MySql,Admin(cfg.Main)).UseAutoSyncStructure(false).Build();
await new LocalSeed(Required("PROOF_ADMIN")).SyncDataAsync(app,new DbConfig {
    SyncDataPath=Path.GetFullPath("src/modules/admin/ZhonTai.Admin.Host/InitData/Admin")},new AppConfig());
Apply(cfg.Main,local,"main.v7");
Apply(cfg.Ods,local,"ods.v5");
Apply(cfg.Ods,local,"ods.v6");
var exec=new P0MigrationExecutor(Admin(cfg.Ods),local);
var manifest=Path.Combine(local,"ods.v6.json");
exec.Rollback(manifest,"20261229.116","empty proof rollback");
exec.Recover(manifest,"20261229.116","empty proof recovery");
exec.Verify(manifest);
Console.WriteLine("Migration .116 upgrade repeat rollback recovery PASS");
Bootstrap.Users(main,cfg.Org,name=>Required("PROOF_"+name));
foreach(var p in cfg.Sources)
{
    using var grants=new MySqlCommand("""
        INSERT INTO int_nd_setting VALUES(@a,1,@page,@timeout,@retry,@version);
        INSERT INTO int_nd_policy VALUES(@a,@org,@i,@company,1,1,@version);
        INSERT INTO int_nd_access VALUES(726122800001003,@org,@a,@i,@company)
        """,main);
    grants.Parameters.AddWithValue("@a",p.Alias);
    grants.Parameters.AddWithValue("@org",cfg.Org);
    grants.Parameters.AddWithValue("@i",p.Instance);
    grants.Parameters.AddWithValue("@company",p.Company);
    grants.Parameters.AddWithValue("@page",p.Page);
    grants.Parameters.AddWithValue("@timeout",p.Timeout);
    grants.Parameters.AddWithValue("@retry",p.Retries);
    grants.Parameters.AddWithValue("@version",p.ProfileVersion);
    grants.ExecuteNonQuery();
    var keys=new Dictionary<long,long[]>();
    foreach(var o in p.Objects.Where(o=>o.Scope is "roster" or "mock_scope" || o.Name=="User"))
    {
        keys[o.Id]=rt.Allowed(p,o);
        foreach(var key in keys[o.Id])
        {
            using var entry=new MySqlCommand("INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES(@a,@id,@k,1,1,0,'TLS-REHEARSAL')",main);
            entry.Parameters.AddWithValue("@a",p.Alias);
            entry.Parameters.AddWithValue("@id",o.Id);
            entry.Parameters.AddWithValue("@k",key);
            entry.ExecuteNonQuery();
        }
    }

}
