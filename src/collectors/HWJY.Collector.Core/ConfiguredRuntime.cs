using System.Text.Json;
using System.Text.RegularExpressions;
using MySqlConnector;

namespace HWJY.Collector.Core;

// This file is supplied by the service owner, never by a web request.
public sealed record DatabaseBinding(string Database,string Role,string Host,uint Port,Guid ServerId,
    string User,string AccountHost,string SecretRef,string? TrustRef=null);
public sealed record SourceBinding(string Alias,string Instance,string Family,string Group,string Database,int Company,
    int Version,Dictionary<string,long> Objects,Dictionary<string,long[]> Roster,int Page=128,int Timeout=20,int Retries=2,Guid? ExpectedServer=null);
public sealed record RuntimeProfile(bool Enabled,string Approval,long Organization,string Main,string Ods,string Log,int ApiPort,
    string TargetPrefix,SourceBinding[] Sources,DatabaseBinding[] Connections,ProcessingBudget? Budget=null);

public sealed class ConfiguredRuntime : ICollectionRuntime,IReadRoster
{
    private readonly RuntimeProfile cfg;
    private readonly bool rehearsal;
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web){UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow};
    public static ConfiguredRuntime Load()
    {
        var file=Environment.GetEnvironmentVariable("HWJY_FORMAL_PROFILE");
        if(string.IsNullOrWhiteSpace(file) || !Path.IsPathFullyQualified(file) ||
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HWJY_G1_LOCAL"))) throw new InvalidOperationException("G1.Environment");
        string text=File.ReadAllText(file);
        if(Environment.GetEnvironmentVariable("HWJY_PROFILE_SHA256")!=Digests.Hash(text)) throw new InvalidDataException("G1.Approval");
        return new(JsonSerializer.Deserialize<RuntimeProfile>(text,Json)!,false);
    }
    public ConfiguredRuntime(RuntimeProfile profile,bool loopbackOnly) : this(profile,loopbackOnly,false) {}

    // Separate process profile: no application, logging, migration or supervisor bindings.
    private record AgentProfile(bool Enabled,string Approval,long Organization,string Ods,
        SourceBinding[] Sources,DatabaseBinding[] Connections);
    public static ConfiguredRuntime LoadAgent()
    {
        var path=Environment.GetEnvironmentVariable("HWJY_AGENT_PROFILE");
        if(string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path) ||
           Environment.GetEnvironmentVariable("HWJY_FORMAL_PROFILE")!=null ||
           Environment.GetEnvironmentVariable("HWJY_G1_LOCAL")!=null) throw new InvalidDataException("G1.Environment");
        var json=File.ReadAllText(path);
        if(Digests.Hash(json)!=Environment.GetEnvironmentVariable("HWJY_AGENT_SHA256")) throw new InvalidDataException("G1.Approval");
        var a=JsonSerializer.Deserialize<AgentProfile>(json,Json)??throw new InvalidDataException("G1.Profile");
        if(a.Connections.Length!=2*a.Sources.Length || a.Connections.Any(b=>b.User!=b.Role) ||
           a.Connections.Select(b=>b.SecretRef).Distinct().Count()!=a.Connections.Length)
            throw new InvalidDataException("G1.Binding");
        return new(new(a.Enabled,a.Approval,a.Organization,"",a.Ods,"",0,"",a.Sources,a.Connections),false,true);
    }
    private ConfiguredRuntime(RuntimeProfile profile,bool loopbackOnly,bool agentOnly)
    {
        cfg=profile;
        rehearsal=loopbackOnly;
        static bool Identifier(string s)=>Regex.IsMatch(s,@"\A[A-Za-z0-9_-]{1,64}\z");
        if(!cfg.Enabled || !Identifier(cfg.Approval) || cfg.Organization<=0 || cfg.Sources.Length==0 ||
            (!agentOnly && (!Identifier(cfg.TargetPrefix) || cfg.ApiPort is <1024 or >65534)) || cfg.Main==cfg.Ods ||
            Budget is {Graph:<1 or >8192} or {Export:<1 or >50000} or {Materialized:<1 or >20000} or {SpoolBytes:<1024 or >536870912})
            throw new InvalidDataException("G1.Configuration");
        using var stream=typeof(ConfiguredRuntime).Assembly.GetManifestResourceStream("HWJY.Collector.Core.catalog.json")!;
        var catalog=JsonSerializer.Deserialize<Dictionary<string,ObjectProfile[]>>(stream,Json)!;
        var ids=new HashSet<long>();
        var groups=new HashSet<(string,int,string)>();
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<SourceProfile> sources=[];
        foreach(var s in cfg.Sources)
        {
            if(!names.Add(s.Alias) || !Identifier(s.Alias) || s.Alias.Length>20 || s.Alias is "activity" or "product" or "synthetic" ||
                !Identifier(s.Instance) || !Identifier(s.Family) || !groups.Add((s.Family,s.Company,s.Group)) ||
                !Identifier(s.Database) || s.Database==cfg.Main || s.Database==cfg.Ods || s.Database==cfg.Log ||
                s.Version<1 || s.Company<1 || s.Page is <1 or >500 || s.Timeout is <1 or >30 || s.Retries is <0 or >4 ||
                !catalog.TryGetValue(s.Group,out var group) || s.Objects.Count!=group.Length) throw new InvalidDataException("G1.Directory");
            var objects=group.Select(o=>o with{Id=s.Objects[o.Name]}).OrderBy(o=>o.Id).ToArray();
            if(objects.Any(o=>o.Id<=0 || !ids.Add(o.Id))) throw new InvalidDataException("G1.Object");
            var p=new SourceProfile(s.Alias,s.Instance,s.Company,s.Database,objects,s.Version,s.Page,s.Timeout,s.Retries,"ConsistentKeyset");
            foreach(var obj in objects.Where(o=>o.Scope=="roster" || o.Name=="User")) Allowed(p,obj);
            sources.Add(p);
        }
        Settings=new(cfg.Organization,0,0,cfg.Main,cfg.Log,cfg.Ods,sources.ToArray(),new());
        foreach(var b in cfg.Connections)
        {
            if(!Identifier(b.Database) || !Identifier(b.User) || b.ServerId==Guid.Empty || b.Port is 0 or >65535 ||
                !Regex.IsMatch(b.SecretRef,@"\AHWJY_SECRET_[A-Z0-9_]+\z") ||
                (rehearsal ? b.Host!="127.0.0.1" : Uri.CheckHostName(b.Host)==UriHostNameType.Unknown ||
                    !Regex.IsMatch(b.TrustRef??"",@"\AHWJY_CA_[A-Z0-9_]+\z"))) throw new InvalidDataException("G1.Binding");
        }
        // Configured center has identifiers only. Reject legacy mixed profiles even if no task runs.
        if(!agentOnly && !rehearsal)
        {
            var allowed=new HashSet<(string,string)> {
                (cfg.Main,"g1_query"),(cfg.Main,"g1_govern"),(cfg.Main,"g1_app"),
                (cfg.Ods,"g1_ods_query"),(cfg.Ods,"g1_work"),(cfg.Ods,"g1_center"),(cfg.Log,"g1_log") };
            if(cfg.Connections.Any(b=>!allowed.Contains((b.Database,b.Role)) || b.User!=b.Role) ||
               cfg.Sources.Any(s=>!s.ExpectedServer.HasValue || s.ExpectedServer==Guid.Empty ||
                   cfg.Connections.Any(b=>b.ServerId==s.ExpectedServer)))
                throw new InvalidDataException("G1.CenterBinding");
        }
        foreach(var family in cfg.Sources.GroupBy(s=>(s.Family,s.Company)))
        {
            if(family.Select(s=>(s.Database,Server(Source(s.Alias)))).Distinct().Count()!=1)
                throw new InvalidDataException("G1.Family");
        }
        if(sources.Select(s=>s.Instance).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=sources.Count ||
            cfg.Connections.GroupBy(b=>b.Database).Any(g=>g.Select(b=>b.ServerId).Distinct().Count()!=1) ||
            cfg.Connections.GroupBy(b=>(b.Role,b.Database)).Any(g=>g.Count()!=1))
            throw new InvalidDataException("G1.Binding");
        foreach(var p in sources)
        {
            if(!agentOnly && !rehearsal) continue;
            var source=Binding(p.Database,$"g1_{p.Alias}_read");
            if(!rehearsal)
            {
                Binding(cfg.Ods,$"g1_{p.Alias}_agent");
                if(cfg.Connections.Any(b=>(b.Database==cfg.Main || b.Database==cfg.Ods) && b.ServerId==source.ServerId))
                    throw new InvalidDataException("G1.Isolation");
            }
        }
        if(!rehearsal && !agentOnly)
        {
            foreach(var r in new[]{"g1_query","g1_govern","g1_app"}) Binding(cfg.Main,r);
            foreach(var r in new[]{"g1_ods_query","g1_work","g1_center"}) Binding(cfg.Ods,r);
            Binding(cfg.Log,"g1_log");
        }
    }
    public void CheckAgent(SourceProfile profile)
    {
        // Reject any grant outside this object group and the five entry points.
        static void Check(MySqlConnection connection,HashSet<string> expected)
        {
            using var cmd=new MySqlCommand("SHOW GRANTS FOR CURRENT_USER",connection);
            using var reader=cmd.ExecuteReader();
            while(reader.Read())
            {
                var line=reader.GetString(0);
                if(line.Contains("WITH GRANT OPTION",StringComparison.OrdinalIgnoreCase) ||
                   !line.Contains(" TO ") || !(line.StartsWith("GRANT USAGE ON *.* TO ") ||
                   expected.Remove(line[..line.IndexOf(" TO ",StringComparison.Ordinal)])))
                    throw new InvalidDataException("G1.Grants");
            }
            if(expected.Count!=0) throw new InvalidDataException("G1.Grants");
        }
        using var source=Reader(profile);
        Check(source,profile.Objects.Select(o=>$"GRANT SELECT ON `{profile.Database}`.`{o.Name}`").ToHashSet());
        using var agent=Agent(profile);
        string[] actions=["claim","renew","stage","publish","fail"];
        Check(agent,actions.Select(action=>$"GRANT EXECUTE ON PROCEDURE `{Settings.Ods}`.`sp_nd_{action}`").ToHashSet());
    }
    private DatabaseBinding Binding(string db,string role)=>cfg.Connections.Single(b=>b.Database==db && b.Role==role);
    private static string Resolve(string key)=>Environment.GetEnvironmentVariable(key) is {Length:>0} value?value:throw new InvalidDataException("G1.Secret");
    public string Connection(string db,string role)
    {
        var b=Binding(db,role);
        var cs=new MySqlConnectionStringBuilder {Server=b.Host,Port=b.Port,Database=db,UserID=b.User,Password=Resolve(b.SecretRef),
            SslMode=rehearsal?MySqlSslMode.Required:MySqlSslMode.VerifyFull,ConnectionTimeout=5,DefaultCommandTimeout=30,
            MaximumPoolSize=12,AllowLoadLocalInfile=false,AllowUserVariables=false,ConnectionReset=true};
        if(!rehearsal) cs.SslCa=Resolve(b.TrustRef!);
        return cs.ConnectionString;
    }
    public void Verify(MySqlConnection db,string name,string role,MySqlTransaction? tx=null)
    {
        var b=Binding(name,role);
        using var cmd=new MySqlCommand("SELECT CONCAT(@@server_uuid,'/',DATABASE(),'/',CURRENT_USER())",db,tx);
        using var tls=new MySqlCommand("SHOW SESSION STATUS LIKE 'Ssl_cipher'",db,tx);
        using(var status=tls.ExecuteReader())
            if(!status.Read() || string.IsNullOrEmpty(status.GetString(1))) throw new InvalidDataException("G1.Tls");
        if(cmd.ExecuteScalar()?.ToString()!=$"{b.ServerId}/{name}/{b.User}@{b.AccountHost}") throw new InvalidDataException("G1.Identity");
    }
    public MySqlConnection Open(string db,string role)
    {
        var con=new MySqlConnection(Connection(db,role));
        try {con.Open();Verify(con,db,role);return con;} catch {con.Dispose();throw;}
    }
    public MySqlConnection Reader(SourceProfile p)
    {
        Match(p);
        var con=Open(p.Database,$"g1_{p.Alias}_read");
        try
        {
            using var cmd=new MySqlCommand("SHOW GRANTS FOR CURRENT_USER",con);
            using var r=cmd.ExecuteReader();
            bool read=false;
            while(r.Read())
            {
                var grant=r.GetString(0);
                if(grant.StartsWith("GRANT USAGE ON ",StringComparison.Ordinal)) continue;
                if(!Regex.IsMatch(grant,@"^GRANT SELECT( \([`a-zA-Z0-9_, ]+\))? ON ") || grant.Contains("WITH GRANT OPTION"))
                    throw new InvalidDataException("G1.ReadOnly");
                read=true;
            }
            return read?con:throw new InvalidDataException("G1.ReadOnly");
        }
        catch {con.Dispose();throw;}
    }
    private void Match(SourceProfile p)
    {
        var expected=Source(p.Alias) with{Boundary=p.Boundary,Page=p.Page,Retries=p.Retries,Timeout=p.Timeout,ProfileVersion=p.ProfileVersion};
        if(expected.Fingerprint!=p.Fingerprint) throw new InvalidDataException("G1.Source");
    }
    public MySqlConnection Agent(SourceProfile p){Match(p);return Open(cfg.Ods,$"g1_{p.Alias}_agent");}
    public SourceProfile Source(string alias)=>Settings.Sources.Single(p=>p.Alias==alias);
    public SourceProfile Legacy(SourceProfile p,string hash)=>throw new InvalidDataException("G1.Contract");
    public RuntimeSettings Settings {get;}
    public ProcessingBudget Budget=>cfg.Budget??new();
    public bool LoopbackOnly=>cfg.Connections.All(b=>b.Host=="127.0.0.1");
    public string Approval=>cfg.Approval;
    public int ApiPort=>cfg.ApiPort;
    public string TargetPrefix=>cfg.TargetPrefix;
    public bool Local=>false;
    public bool Extended=>true;
    public void Probe(string phase){}
    private SourceBinding SourceConfig(SourceProfile p)=>cfg.Sources.Single(s=>s.Alias==p.Alias && s.Company==p.Company && s.Database==p.Database && s.Instance==p.Instance);
    public Guid Server(SourceProfile p)=>cfg.Main!="" && !rehearsal ? SourceConfig(p).ExpectedServer!.Value : Binding(p.Database,$"g1_{p.Alias}_read").ServerId;
    public string Family(SourceProfile p)=>SourceConfig(p).Family;
    public string Group(SourceProfile p)=>SourceConfig(p).Group switch {
        "master"=>"Company","flow"=>"Sheet","campaign"=>"Sails","pack"=>"ApplyCode","events"=>"SailsScanLog","redeem"=>"t_activity_user",_=>throw new InvalidDataException()};
    public IReadRoster Roster=>this;
    public bool PhysicalScope(SourceProfile source)=>false;
    public long[] Allowed(SourceProfile p,ObjectProfile o)
    {
        var s=SourceConfig(p);
        if(!s.Objects.TryGetValue(o.Name,out var id) || id!=o.Id || !s.Roster.TryGetValue(o.Name,out var keys)) throw new InvalidDataException("G1.Scope");
        return new ApprovedKeys(s.Alias,s.Instance,s.Company,s.Database,new(){[id]=keys}).Allowed(p,o);
    }
}
