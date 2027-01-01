using FreeSql;
using Microsoft.AspNetCore.Identity;
using MySqlConnector;
using ZhonTai.Admin.Core.Configs;
using ZhonTai.Admin.Core.Db;
using ZhonTai.Admin.Domain.User;
using System.Text.Json;

if (args.Length!=1 || Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")!="Development")
    throw new InvalidOperationException();
var cfg=JsonDocument.Parse(Console.ReadLine()).RootElement;
string Get(string key)=>cfg.GetProperty(key).GetString();
var kind=Get("kind");
var basePath=Path.GetFullPath("database/mysql");
if(kind=="A05") Environment.SetEnvironmentVariable("HWJY_CHANNEL_LAB","synthetic-v1");
foreach(var log in new[]{true,false}){
    var database=Get(log?"log":"main");
    var user=Get("migrator");
    var connection=new MySqlConnectionStringBuilder{
        Server=kind=="PUB"?"db":"127.0.0.1",Port=uint.Parse(Get("port")),Database=database,
        UserID=user,Password=Get("password"),SslMode=MySqlSslMode.Required,Pooling=false
    }.ConnectionString;
    using var db=new MySqlConnection(connection);
    db.Open();
    var plan=Path.GetFullPath(log?"database/mysql/dev-log.json":Get("manifest"));
    var id=Guid.Parse(Get("uuid"));
    async Task Parents(){
        if(Convert.ToInt64(new MySqlCommand("SELECT COUNT(*) FROM base_user",db).ExecuteScalar())!=0)return;
        using var app=new FreeSqlBuilder().UseConnectionString(DataType.MySql,connection).UseAutoSyncStructure(false).Build();
        await new LocalSeed(Get("admin")).SyncDataAsync(app,new DbConfig{
            SyncDataPath=Path.GetFullPath("src/modules/admin/ZhonTai.Admin.Host/InitData/Admin")
        },new AppConfig());
    }
    if(kind=="G1"&&!log){
        if(new MySqlCommand("SELECT @@server_uuid",db).ExecuteScalar()?.ToString()!=id.ToString())throw new Exception("G1 identity");
        var core=Path.Combine(basePath,"dev-main.json");
        if(Convert.ToInt64(new MySqlCommand("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE()",db).ExecuteScalar())==0){
            new P0MigrationExecutor(connection,basePath).Apply(core,"HWJY-LOCAL-DEMO");
            await Parents();
            new P0MigrationExecutor(connection,Path.GetDirectoryName(plan)).Apply(plan,"HWJY-LOCAL-DEMO");
        }
    }
    if(kind=="PUB"&&!log && args[0]=="install" &&
        new MySqlCommand("SELECT @@server_uuid",db).ExecuteScalar()?.ToString()==id.ToString()){
        var executor=new P0MigrationExecutor(connection,basePath);
        executor.Apply(plan,"HWJY-LOCAL-DEMO");
        executor.Verify(plan);
        await Parents();
    }
    var state=P0ReleasePreflight.Check(db,plan,id,database,user+"@%");
    Console.WriteLine($"{kind} {database} {state}");
    if(args[0]=="install"&&state=="Empty"){
        var executor=new P0MigrationExecutor(connection,Path.GetDirectoryName(plan));
        executor.Apply(plan,"HWJY-LOCAL-DEMO");
        executor.Verify(plan);
    }
    if(P0ReleasePreflight.Check(db,plan,id,database,user+"@%")!="Complete")throw new Exception("preflight");
    if(log || args[0]!="install")continue;
    await Parents();
    using var tx=db.BeginTransaction();
    var name=Get("actor");
    using var probe=new MySqlCommand("SELECT COUNT(*) FROM base_user WHERE UserName=@name",db,tx);
    probe.Parameters.AddWithValue("@name",name);
    if(Convert.ToInt64(probe.ExecuteScalar())!=0)continue;
    if(kind=="A03") new MySqlCommand(File.ReadAllText("database/mysql/experiments/traceability/lab.sql"),db,tx).ExecuteNonQuery();
    using var command=new MySqlCommand(Get("seed")+"""
        INSERT INTO base_user(Id,TenantId,UserName,Name,Avatar,Password,PasswordEncryptType,OrgId,Type,Enabled,IsDeleted)
        VALUES(@uid,0,@name,'本地模拟办理员','/g1-local-avatar.svg',@hash,1,@org,1,1,0);
        INSERT INTO base_user_org(Id,UserId,OrgId,IsManager) VALUES(@uid,@uid,@org,0);
        INSERT INTO base_user_role(Id,UserId,RoleId) VALUES(@uid,@uid,@role);
        INSERT INTO base_role_permission(Id,RoleId,PermissionId)
          SELECT 890600000000000000+ROW_NUMBER() OVER(ORDER BY p.Id),@role,p.Id FROM base_permission p
          WHERE p.Enabled=1 AND p.IsDeleted=0 AND (p.Id IN (161227168497733,161227168763974)
            OR p.Path='/platform/workbench' OR
        """+Get("grants")+") AND NOT EXISTS (SELECT 1 FROM base_role_permission r WHERE r.RoleId=@role AND r.PermissionId=p.Id);",db,tx);
    command.Parameters.AddWithValue("@name",name);
    command.Parameters.AddWithValue("@org",long.Parse(Get("org")));
    command.Parameters.AddWithValue("@uid",long.Parse(Get("uid")));
    command.Parameters.AddWithValue("@role",long.Parse(Get("role")));
    command.Parameters.AddWithValue("@hash",new PasswordHasher<UserEntity>().HashPassword(new UserEntity{UserName=name},Get("actorKey")));
    command.ExecuteNonQuery();
    tx.Commit();
}
Console.WriteLine("Verified "+kind);
