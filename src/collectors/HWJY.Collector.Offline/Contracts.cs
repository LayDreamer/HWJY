using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using HWJY.Collector.Core;

namespace HWJY.Collector.Offline;

// Strictly synthetic, no endpoint, connection string, SQL or provider selection.
public sealed record Identity(string Source, string Instance, int Company, string Org, string Book);
public sealed record Plan(Identity Scope, bool Synthetic, bool Formal, string Approval, string[] Objects,
    int Page, int TimeoutMs, int Retries, string FirstPeriod, string LastPeriod);
public sealed record Image(Identity Identity, string Snapshot, int Count, Row[] Rows);
public sealed record Window(DateTimeOffset? After, DateTimeOffset Through, TimeSpan Overlap);
public sealed record Row(Identity Scope, string Object, string Id, int Version, DateOnly BusinessDate,
    DateTimeOffset Changed, string Batch, string Status, string Original, DateOnly From, DateOnly? Until,
    Dictionary<string,string> Data)
{
    [JsonIgnore] public string Locator => JsonSerializer.Serialize(new { Scope, Object, Id, Version });
    public string Get(string key) => Data[key];
    public bool Active(DateOnly on) => From <= on && (Until == null || on < Until)
        && Status is not ("Void" or "Cancelled" or "Left");
    public bool Overlaps(Row other) => (Until == null || other.From < Until) &&
        (other.Until == null || From < other.Until);
}
public sealed record Shape(string Name, string Fields, string States, string Depends = "")
{
    public string[] Names => Fields.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    [JsonIgnore] public string Schema => Digests.Hash("synthetic-v1/" + JsonSerializer.Serialize(new {Name,Fields,States,Depends}));
}
public sealed record Issue(string Code, string Key, bool Blocks);
public sealed class Review
{
    private readonly List<Issue> issues = [];
    public IReadOnlyList<Issue> Issues => issues.AsReadOnly();
    public bool Blocked => issues.Any(i => i.Blocks);
    public void Flag(Row r, string code, bool blocks = true) =>
        issues.Add(new(code, Digests.Hash(r.Locator), blocks));
    public void Duplicates(IEnumerable<Row> rows, Func<Row,string> key, string code)
    {
        foreach (var g in rows.GroupBy(key).Where(g => g.Count() > 1))
            foreach (var r in g) Flag(r, code);
    }
}
public abstract class Adapter(string source, params Shape[] shapes)
{
    public string Source => source;
    public IReadOnlyList<Shape> Shapes => Array.AsReadOnly(shapes);
    public Identity Fixture => new(Source, "hwjy_src01_" + Source, 901, Source + "-ORG", Source + "-BOOK");
    public abstract void Check(Row[] rows, Plan plan, Review review);
    public static bool Period(string? p) => p?.Length == 7 &&
        DateOnly.TryParseExact(p + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    public void Authorize(Plan? p)
    {
        if (p is not { Synthetic:true, Formal:false, Approval:"SYNTHETIC-ONLY",
            Page:>=1 and <=500, TimeoutMs:>=1 and <=30000, Retries:>=0 and <=3 } ||
            p.Scope != Fixture || !Period(p.FirstPeriod) || !Period(p.LastPeriod) ||
            string.CompareOrdinal(p.FirstPeriod,p.LastPeriod)>0 ||
            p.Objects is not {Length:>0} || p.Objects.Distinct().Count()!=p.Objects.Length ||
            p.Objects.Any(n => !Shapes.Any(s=>s.Name==n)) ||
            shapes.Where(s=>p.Objects.Contains(s.Name)).Any(s=>
                s.Depends.Split(' ',StringSplitOptions.RemoveEmptyEntries).Except(p.Objects).Any()))
            throw new InvalidDataException("SRC.Scope");
    }
    internal (Row[], Review) Inspect(Plan p, Image image, CancellationToken ct)
    {
        if (image.Identity != Fixture || string.IsNullOrWhiteSpace(image.Snapshot) ||
            image.Rows is not { Length: > 0 and <= 10000 } || image.Count != image.Rows.Length)
            throw new InvalidDataException("SRC.IdentityOrCount");
        Review review = new();
        List<Row> valid = [];
        foreach (var r in image.Rows)
        {
            ct.ThrowIfCancellationRequested();
            if (r == null || r.Scope != Fixture || !p.Objects.Contains(r.Object))
                throw new InvalidDataException("SRC.RowScope");
            var s = shapes.Single(x => x.Name==r.Object);
            if (r.Data == null || r.Data.Count != s.Names.Length || s.Names.Any(k=>
                !r.Data.TryGetValue(k,out var v) || string.IsNullOrWhiteSpace(v) || v.Length>512) ||
                string.IsNullOrWhiteSpace(r.Id) || r.Id.Length>1024 || r.Original==null ||
                string.IsNullOrWhiteSpace(r.Batch) || r.Version<1 || r.Changed==default ||
                r.From==default || r.BusinessDate==default || r.Until<=r.From ||
                !s.States.Split(' ').Contains(r.Status))
                review.Flag(r,"Shape");
            else valid.Add(r);
        }
        List<Row> unique = [];
        foreach (var g in valid.GroupBy(x=>x.Locator))
        {
            // Batch identifies the observation, not the source revision.
            if (g.Select(x=>JsonSerializer.Serialize(x with {
                    Batch="", Data=x.Data.OrderBy(k=>k.Key,StringComparer.Ordinal).ToDictionary()
                })).Distinct().Count()>1)
            {
                review.Flag(g.First(),"VersionConflict");
                continue;
            }
            unique.Add(g.First());
            foreach (var duplicate in g.Skip(1)) review.Flag(duplicate,"Replay",false);
        }
        var rows=unique.OrderBy(x=>x.Changed).ThenBy(x=>x.Locator,StringComparer.Ordinal).ToArray();
        foreach(var group in rows.GroupBy(x=>(x.Object,x.Id)))
        {
            var versions=group.OrderBy(x=>x.Version).ToArray();
            for(int i=1;i<versions.Length;i++)
                if(versions[i].Changed<versions[i-1].Changed) review.Flag(versions[i],"VersionTime");
        }
        Check(rows,p,review);
        return (rows,review);
    }
}
public static class Wire
{
    private static readonly JsonSerializerOptions Strict=new()
    {
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties=false, RespectRequiredConstructorParameters=true,
        RespectNullableAnnotations=true, MaxDepth=12
    };
    public static T Parse<T>(string text) => JsonSerializer.Deserialize<T>(text,Strict)
        ?? throw new InvalidDataException("SRC.Format");
    public static T Load<T>(string source,string file)
    {
        var path=Path.Combine(AppContext.BaseDirectory,source,file+".json");
        if(new FileInfo(path).Length>8_388_608) throw new InvalidDataException("SRC.Size");
        return Parse<T>(File.ReadAllText(path,new System.Text.UTF8Encoding(false,true)));
    }
}
