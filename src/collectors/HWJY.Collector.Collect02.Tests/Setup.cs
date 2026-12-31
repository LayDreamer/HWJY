using HWJY.Collector.Core;
using MySqlConnector;
using Nanda.Segments;
using System.Text.Json;

internal static partial class Lab
{
    static void Pass(string text)=>Console.WriteLine("PASS "+text);
    static void Check(bool ok,string text){ if(!ok) throw new InvalidDataException("Check."+text); }
    static string FileSql(string file)=>File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"sql",file+".sql"));
    const string MainDb="collect02_main", OdsDb="hwjy_g103_ods";
    static MySqlConnection Stage()
    {
        var b=new MySqlConnectionStringBuilder {Server="127.0.0.1",Port=uint.Parse(Env("ODS")),UserID="nd_stage",
            Database=OdsDb,Password=Env("ODS_APP"),AllowUserVariables=true,Pooling=false,SslMode=MySqlSslMode.Required};
        var db=new MySqlConnection(b.ConnectionString);
        db.Open();
        Check(S(db,"SELECT @@hostname")==Env("ODS_HOST"),"stage identity");
        return db;
    }
    sealed class Runtime(Plan plan):ICollectionRuntime
    {
        public RuntimeSettings Settings {get;}=new(71,0,0,MainDb,"",OdsDb,
            [plan.Profile(Plan.Catalog()) with { Strategy="Segmented", Retries=2 }],new());
        public int ApiPort=>0;
        public bool Local=>true;
        public bool Extended=>true;
        public string TargetPrefix=>"collect02";
        public Guid Server(SourceProfile p)=>Guid.Parse(plan.Instance);
        public string Family(SourceProfile p)=>"Nanda";
        public string Group(SourceProfile p)=>"all";
        public void Probe(string phase){}
        public IReadRoster Roster=>new ApprovedKeys("Nanda",plan.Instance,1,"hwjy_g103_source",
            Settings.Sources[0].Objects.Where(t=>plan.Scope[t.Name].Keys!=null).ToDictionary(t=>t.Id,t=>plan.Scope[t.Name].Keys!));
        public SourceProfile Source(string alias)=>Settings.Sources.Single(p=>p.Alias==alias);
        public SourceProfile Legacy(SourceProfile profile,string hash)=>throw new NotSupportedException();
        public MySqlConnection Reader(SourceProfile source)=>Lab.Open(true);
        public MySqlConnection Agent(SourceProfile source)=>Stage();
        public string Connection(string db,string account)
        {
            Check(db==MainDb ? account is "g1_query" or "g1_govern" :
                db==OdsDb && account is "g1_center" or "g1_ods_query" or "offline_stage","binding");
            return new MySqlConnectionStringBuilder {Server="127.0.0.1",Port=uint.Parse(Env("ODS")),UserID=account,
                Password=Digests.Hash(Env("MAIN_APP")+account)[..32],Database=db,Pooling=true,
                SslMode=MySqlSslMode.Required,TreatTinyAsBoolean=false}.ConnectionString;
        }
        public void Verify(MySqlConnection c,string db,string account,MySqlTransaction? tx=null)
        {
            using var q=new MySqlCommand("SELECT CONCAT(@@hostname,':',DATABASE(),':',SUBSTRING_INDEX(CURRENT_USER(),'@',1))",c,tx);
            Check((string)q.ExecuteScalar()! == Env("ODS_HOST")+":"+db+":"+account,"db identity");
        }
        public MySqlConnection Open(string db,string account)
        {
            var c=new MySqlConnection(Connection(db,account));c.Open();Verify(c,db,account);return c;
        }
    }
    static void Setup(MySqlConnection ods,MySqlConnection main,Plan p)
    {
        Exec(main,"CREATE DATABASE collect02_main CHARACTER SET utf8mb4 COLLATE utf8mb4_bin; USE collect02_main");
        string g1=FileSql("001.ods");
        Exec(ods,"CREATE USER 'g1_def'@'%' ACCOUNT LOCK; GRANT SELECT,UPDATE,INSERT,EXECUTE ON hwjy_g103_ods.* TO 'g1_def'@'%'");
        Exec(ods,g1[..g1.IndexOf("CREATE DEFINER='g1_def'@'%' PROCEDURE sp_nd_stage",StringComparison.Ordinal)]);
        Exec(ods,FileSql("005.ods").Split("DROP PROCEDURE")[0]+FileSql("007.ods").Split("DROP PROCEDURE")[0]);
        Exec(main,FileSql("004.main").Split("START TRANSACTION")[0]);
        var policy=FileSql("007.main");
        Exec(main,policy[policy.IndexOf("CREATE TABLE int_nd_duty",StringComparison.Ordinal)..].Split("CREATE TABLE int_nd_plan")[0]+
            "ALTER TABLE int_nd_task ADD COLUMN policy_revision INT NOT NULL DEFAULT 1;");
        Exec(main,FileSql("001.main").Split("CREATE TABLE dq_issue")[1] is var tail ?
            "CREATE TABLE dq_issue"+tail.Split("CREATE TABLE std_projection_applied")[0] : throw new InvalidDataException());
        Exec(main,FileSql("candidate"));
        string ddl=FileSql("001.main");
        Exec(main,ddl[ddl.IndexOf("CREATE TABLE std_projection_applied",StringComparison.Ordinal)..].Split("START TRANSACTION")[0]);
        foreach(var (db,name) in new[]{(main,"main"),(ods,"ods")})
        {
            Exec(db,FileSql(name+".up"));
            Exec(db,FileSql(name+".down"));
            Check(S(db,"SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name LIKE '%c02%'")=="0","down");
            Exec(db,FileSql(name+".up"));
            Pass(name+" up / empty down / up");
        }
        foreach(string role in new[]{"g1_govern","g1_query","g1_center","g1_ods_query","offline_stage"})
        {
            var secret=Digests.Hash(Env("MAIN_APP")+role)[..32];
            Exec(ods,$"CREATE USER '{role}'@'%' IDENTIFIED BY '{secret}' REQUIRE SSL");
        }
        Exec(ods,"""
            GRANT SELECT ON collect02_main.* TO 'g1_govern'@'%';
            GRANT UPDATE ON collect02_main.int_nd_task TO 'g1_govern'@'%';
            GRANT UPDATE ON collect02_main.mdm_d01_scope TO 'g1_govern'@'%';
            GRANT INSERT,UPDATE ON collect02_main.mdm_d01_rule TO 'g1_govern'@'%';
            GRANT INSERT ON collect02_main.std_d01_audit TO 'g1_govern'@'%';
            GRANT INSERT,UPDATE ON collect02_main.std_c02_batch TO 'g1_govern'@'%';
            GRANT INSERT ON collect02_main.std_c02_line TO 'g1_govern'@'%';
            GRANT INSERT,UPDATE ON collect02_main.std_c02_cursor TO 'g1_govern'@'%';
            GRANT INSERT ON collect02_main.std_c02_receipt TO 'g1_govern'@'%';
            GRANT INSERT ON collect02_main.std_projection_applied TO 'g1_govern'@'%';
            GRANT INSERT,UPDATE ON collect02_main.std_d01_fact TO 'g1_govern'@'%';
            GRANT INSERT,UPDATE ON collect02_main.dq_d01_case TO 'g1_govern'@'%';
            GRANT INSERT,UPDATE ON collect02_main.dq_issue TO 'g1_govern'@'%';
            GRANT SELECT ON collect02_main.* TO 'g1_query'@'%';
            GRANT EXECUTE ON PROCEDURE hwjy_g103_ods.sp_nd_schedule TO 'g1_center'@'%';
            GRANT SELECT ON hwjy_g103_ods.int_run TO 'g1_center'@'%';
            GRANT SELECT ON hwjy_g103_ods.int_c02_release TO 'g1_center'@'%';
            GRANT INSERT,UPDATE,SELECT ON hwjy_g103_ods.int_nd_guard TO 'g1_center'@'%';
            GRANT INSERT ON hwjy_g103_ods.int_nd_permit TO 'g1_center'@'%';
            GRANT EXECUTE ON PROCEDURE hwjy_g103_ods.sp_nd_claim TO 'nd_stage'@'%';
            GRANT EXECUTE ON PROCEDURE hwjy_g103_ods.sp_nd_fail TO 'nd_stage'@'%';
            GRANT EXECUTE ON PROCEDURE hwjy_g103_ods.sp_nd_renew TO 'nd_stage'@'%';
            GRANT SELECT ON hwjy_g103_ods.int_c02_release TO 'g1_ods_query'@'%';
            GRANT SELECT ON hwjy_g103_ods.ods_c02_rows TO 'g1_ods_query'@'%';
            GRANT SELECT ON hwjy_g103_ods.ods_c02_offline TO 'g1_ods_query'@'%';
            GRANT SELECT ON hwjy_g103_ods.ods_c02_file TO 'g1_ods_query'@'%';
            GRANT SELECT,INSERT,UPDATE ON hwjy_g103_ods.ods_c02_file TO 'offline_stage'@'%';
            GRANT SELECT,INSERT ON hwjy_g103_ods.ods_c02_raw TO 'offline_stage'@'%';
            """);
        Exec(main,$"""
            INSERT INTO int_nd_policy VALUES('Nanda',71,'{p.Instance}',1,1,1,1);
            INSERT INTO int_nd_duty VALUES(71,5,'operate');
            INSERT INTO int_nd_setting VALUES('Nanda',1,500,30,2,1);
            """);
        Authorize(ods,p);
        Exec(ods,$"INSERT INTO int_nd_floor VALUES('{p.Instance}',71,1,'Nanda',1)");
        foreach(var o in Plan.Catalog())
        {
            Exec(ods,$"""
                INSERT INTO int_source_object(id,source_instance_id,database_name,object_name,scope_key,agent,projector_id,
                  profile_ref,approval_ref,profile_ver,schema_digest,profile,enabled)
                VALUES({o.Id},'{p.Instance}','hwjy_g103_source','{o.Name}','1','nd_stage','Nanda','{p.Fingerprint}',
                  'SYNTHETIC',1,'{Digests.Hash(JsonSerializer.Serialize(o))}',JSON_OBJECT('ref','{p.Fingerprint}','contract','segment'),1);
                INSERT INTO int_checkpoint(source_object_id,scope_key) VALUES({o.Id},'1');
                """);
            if(p.Scope[o.Name].Keys!=null)
                Exec(main,$"INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis) VALUES('Nanda',{o.Id},1,1,1,5,'synthetic')");
        }
    }
}
