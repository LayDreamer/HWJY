using MySqlConnector;
namespace HWJY.Collector.Core;

public sealed record RuntimeSettings(long Org, long Category, long Uom, string Main, string Log, string Ods, SourceProfile[] Sources,
    Dictionary<string, string[]> UnsampledProductFields);
public interface IReadRoster
{
    long[] Allowed(SourceProfile source, ObjectProfile table);
    bool PhysicalScope(SourceProfile source);
}

public interface ICollectionRuntime
{
    RuntimeSettings Settings { get; }
    ProcessingBudget Budget => new();
    int ApiPort { get; }
    bool Local { get; }
    Guid Server(SourceProfile profile);
    string Family(SourceProfile profile);
    string Group(SourceProfile profile);
    void Probe(string phase);
    IReadRoster Roster { get; }
    bool Extended { get; }
    string TargetPrefix { get; }
    SourceProfile Source(string alias);
    SourceProfile Legacy(SourceProfile profile,string hash);
    MySqlConnection Reader(SourceProfile source);
    MySqlConnection Agent(SourceProfile source);
    MySqlConnection Open(string db, string account);
    string Connection(string db, string account);
    void Verify(MySqlConnection connection,string db,string account,MySqlTransaction? tx=null);
}


public sealed record ApprovedKeys(string Alias,string Instance,int Company,string Database,
    Dictionary<long,long[]> Entries,bool Physical=false) : IReadRoster
{
    public SourceProfile Bind(ICollectionRuntime runtime,SourceProfile profile,int revision)
    {
        var envelope=new {
            runtime.Settings.Org,server=runtime.Server(profile),profile.Instance,profile.Company,
            family=runtime.Family(profile),group=runtime.Group(profile),revision,Physical,
            members=Entries.OrderBy(e=>e.Key).Select(e=>new {e.Key,keys=e.Value.Order()})
        };
        return profile with{Boundary=Digests.Hash(System.Text.Json.JsonSerializer.Serialize(envelope))};
    }
    public bool PhysicalScope(SourceProfile source)=>Physical;
    public long[] Allowed(SourceProfile source,ObjectProfile table)
    {
        if (source.Alias!=Alias || source.Instance!=Instance || source.Company!=Company || source.Database!=Database ||
            !source.Objects.Contains(table) || !Entries.TryGetValue(table.Id,out var keys) || keys.Length is 0 or >100000 ||
            keys.Any(x=>x<=0) || keys.Distinct().Count()!=keys.Length) throw new InvalidDataException("G1.Scope");
        return keys.Order().ToArray();
    }
}

public sealed record ProcessingBudget(int Graph=2048,int Export=20000,int Materialized=10000,long SpoolBytes=268435456);
