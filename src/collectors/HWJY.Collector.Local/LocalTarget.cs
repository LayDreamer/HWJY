using System.Text.Json;
using HWJY.Collector.Core;
using MySqlConnector;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("ZhonTai.Admin.Tests")]
namespace HWJY.Collector.Local;

public sealed record Endpoint(int Port, Guid Uuid, string Id, string Volume);
public sealed record Proof(string Stack, bool Ready, Endpoint Source, Endpoint Main, Endpoint Ods);

// Only this local composition knows the demo stack. Formal clients must supply a separately approved connection factory.
public sealed class LocalTarget : ICollectionRuntime
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly string directory;
    private readonly Proof proof;
    public RuntimeSettings Settings { get; }
    public int ApiPort => !IsLab ? 18472 : proof.Source.Port == 35511 ? 18512 : proof.Source.Port is 35501 or 35521 ? 18502 : proof.Source.Port == 35491 ? 18492 : 18482;
    public bool Extended { get; }
    public bool Local => true;
    public IReadRoster Roster {get;}=new LocalRoster();
    public void Probe(string phase)=>LocalProbe.Point(phase);
    public Guid Server(SourceProfile p)=>proof.Source.Uuid;
    public string Family(SourceProfile p)=>p.Database;
    public string Group(SourceProfile p)=>p.Alias switch
    {
        "master" or "b_master"=>"Company", "flow" or "b_flow"=>"Sheet",
        "campaign" or "b_campaign"=>"Sails","events" or "b_events"=>"SailsScanLog",
        "pack" or "b_pack"=>"ApplyCode","redeem" or "b_redeem"=>"t_activity_user", _=>p.Alias
    };
    public static SourceProfile[] Sandbox()
    {
        using var file = typeof(LocalTarget).Assembly.GetManifestResourceStream("HWJY.Collector.Local.sandbox.json")!;
        return JsonSerializer.Deserialize<SourceProfile[]>(file, Json)!;
    }
    public static IEnumerable<SourceProfile> Profiles()
    {
        var original = Sandbox();
        foreach(var p in original) yield return p;
        foreach (var p in original)
        {
            var objects = p.Objects.Select(o => o with { Id=o.Id+100 }).ToArray();
            yield return p with { Alias="b_"+p.Alias, Instance="Mirror-"+p.Alias, Database="hwjy_nd_mirror",
                Company=8308, Objects=objects };
        }
        var catalog=original.SelectMany(x=>x.Objects).ToDictionary(o=>o.Name);
        yield return new SourceProfile("bulk","Capacity-Product",9409,"hwjy_nd_volume",
            [catalog["Catgory"] with{Id=611},catalog["Product"] with{Id=612,Budget=new(110000,2097152,134217728,4096)}],
            4,500,30,2,"ConsistentKeyset");
        var line=original.SelectMany(p=>p.Objects).Single(o=>o.Name=="Line");
        yield return new SourceProfile("volume","Capacity-Line",9309,"hwjy_nd_volume",
            [line with { Id=601, Budget=new(110000,2097152,100663296,4096) }],4,500,30,2,"ConsistentKeyset");
    }
    public bool IsLab => proof.Stack == "lab";
    public string TargetPrefix => "TEST-";
    public SourceProfile Source(string alias) => Settings.Sources.Single(x => x.Alias == alias);
    public SourceProfile Legacy(SourceProfile profile,string hash)
    {
        using var legacy=typeof(LocalTarget).Assembly.GetManifestResourceStream("HWJY.Collector.Local.mock.json")!;
        return JsonSerializer.Deserialize<RuntimeSettings>(legacy,Json)!.Sources
            .SingleOrDefault(p=>p.Alias==profile.Alias && p.Instance==profile.Instance && p.Company==profile.Company &&
                p.Database==profile.Database && p.Fingerprint==hash) ?? throw new InvalidDataException("G1.LegacyContract");
    }
    private string Credential(SourceProfile source,string suffix)
    {
        var known=Source(source.Alias);
        if(known.Instance!=source.Instance || known.Database!=source.Database || known.Company!=source.Company)
            throw new InvalidOperationException("G1.Identity");
        return $"g1_{source.Alias}_{suffix}";
    }
    public MySqlConnection Reader(SourceProfile source)=>Open(source.Database,Credential(source,"read"));
    public MySqlConnection Agent(SourceProfile source)=>Open(Settings.Ods,Credential(source,"agent"));
    public string Secret(string key)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(key, "^[a-z_0-9]+$")) throw new InvalidDataException("G1.Secret");
        var value = File.ReadAllText(Path.Combine(directory, key + ".key")).Trim();
        return value.Length == 48 && value.All(char.IsAsciiHexDigit) ? value : throw new InvalidDataException("G1.Secret");
    }

    public LocalTarget() : this(Environment.GetEnvironmentVariable("HWJY_G1_LOCAL"),
        Environment.GetEnvironmentVariable("HWJY_G1_ROOT"), Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"),
        Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"))
    { }

    internal LocalTarget(string? stack, string? root, string? webEnvironment, string? dotnetEnvironment)
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HWJY_FORMAL_PROFILE")))
            throw new InvalidOperationException("G1.FormalDisabled");
        if (stack is not ("demo" or "lab") || string.IsNullOrWhiteSpace(root) ||
            webEnvironment != "Development" || dotnetEnvironment != "Development")
            throw new InvalidOperationException("G1.Disabled");
        var replica=Environment.GetEnvironmentVariable("HWJY_G1_R2_CLONE")=="isolated" && Environment.GetEnvironmentVariable("HWJY_G1_LAB_SLOT")=="r1";
        var slot = Environment.GetEnvironmentVariable("HWJY_G1_ACCEPT_SLOT");
        if (!string.IsNullOrEmpty(slot) && (slot != "parallel" || stack != "lab" ||
            Environment.GetEnvironmentVariable("HWJY_G1_LAB_SLOT") != "r1" ||
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HWJY_G1_R2_CLONE")) ||
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HWJY_FORMAL_PROFILE"))))
            throw new InvalidOperationException("G1.Target");
        directory = Path.GetFullPath(Path.Combine(root, stack));
        if (!Path.IsPathFullyQualified(root) || !directory.EndsWith(Path.Combine("Runtime", replica?"G103-R2-restore":Environment.GetEnvironmentVariable("HWJY_G1_LAB_SLOT")=="r1" ? "G103-R1" : "G1-02", stack), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("G1.Target");
        proof = JsonSerializer.Deserialize<Proof>(File.ReadAllText(Path.Combine(directory, "instances.json")), Json)!;
        int port = Environment.GetEnvironmentVariable("HWJY_G1_LAB_SLOT") switch
        {
            null or "" => stack == "lab" ? 35481 : 35471,
            "r1" when stack == "lab" => replica ? 35511 : slot == "parallel" ? 35521 : 35501,
            "isolated" when stack == "lab" => 35491,
            _ => throw new InvalidOperationException("G1.Target")
        };
        Endpoint[] endpoints = [proof.Source, proof.Ods, proof.Main];
        if (!proof.Ready || proof.Stack != stack || endpoints.Any(x => x.Uuid == Guid.Empty || x.Id.Length != 64 || string.IsNullOrEmpty(x.Volume))
            || !endpoints.Select(x => x.Port).SequenceEqual(Enumerable.Range(port, 3)) || endpoints.Select(x => x.Uuid).Distinct().Count() != 3)
            throw new InvalidOperationException("G1.Target");
        using var stream = typeof(LocalTarget).Assembly.GetManifestResourceStream("HWJY.Collector.Local.mock.json")!;
        Settings = JsonSerializer.Deserialize<RuntimeSettings>(stream, Json)!;
        Extended = Environment.GetEnvironmentVariable("HWJY_G103") == "isolated-v3";
        if (Extended)
        {
            if (!IsLab || port is not (35491 or 35501 or 35511 or 35521) || !File.Exists(Path.Combine(directory, "sandbox.ready")) ||
                File.ReadAllText(Path.Combine(directory, "sandbox.ready")).Trim() != proof.Source.Uuid.ToString())
                throw new InvalidOperationException("G1.Target");
            Settings = Settings with { Sources = [.. Settings.Sources, .. Profiles()] };
        }
        if (IsLab)
        {
            using var fixture = typeof(LocalTarget).Assembly.GetManifestResourceStream("HWJY.Collector.Local.synthetic.json")!;
            Settings = Settings with { Sources = [.. Settings.Sources, JsonSerializer.Deserialize<SourceProfile>(fixture, Json)!] };
        }
    }

    public string Connection(string db, string account)
    {
        var endpoint = EndpointFor(db);
        if (account == "g1_test" && !IsLab) throw new InvalidOperationException("G1.LabOnly");
        return new MySqlConnectionStringBuilder
        {
            Server = "127.0.0.1",
            Port = (uint)endpoint.Port,
            Database = db,
            UserID = account,
            Password = Secret(account),
            SslMode = MySqlSslMode.Required,
            AllowLoadLocalInfile = false,
            ConnectionTimeout = 5,
            DefaultCommandTimeout = 20,
            Pooling = true,
            MaximumPoolSize = 12,
            ConnectionReset = true,
            AllowUserVariables = false
        }.ConnectionString;
    }

    private Endpoint EndpointFor(string db) => db == Settings.Main || db == Settings.Log ? proof.Main :
        db == Settings.Ods ? proof.Ods : Settings.Sources.Any(x => x.Database == db) ? proof.Source :
        throw new InvalidOperationException("G1.Database");

    public void Verify(MySqlConnection connection, string db, string account, MySqlTransaction? tx = null)
    {
        using var cmd = new MySqlCommand("SELECT CONCAT(@@server_uuid,'/',database(),'/',current_user(),'/',@@port,'/',@@datadir)", connection, tx);
        if (cmd.ExecuteScalar()?.ToString() != $"{EndpointFor(db).Uuid}/{db}/{account}@%/3306//var/lib/mysql/")
            throw new InvalidOperationException("G1.Identity");
    }

    public MySqlConnection Open(string db, string account)
    {
        var connection = new MySqlConnection(Connection(db, account));
        try
        {
            connection.Open();
            Verify(connection, db, account);
            return connection;
        }
        catch { connection.Dispose(); throw; }
    }
}
