using System.Text.Json;
using HWJY.Collector.Core;

namespace Nanda.Segments;

public record Limits(int Page = 500, int Width = 10000, int Pages = 4096, int Segments = 2048,
    int Rows = 500000, long Bytes = 512L << 20, int Seconds = 900, int Lease = 90, int Attempts = 6)
{
    public void Check()
    {
        if (Page is < 1 or > 500 || Width is < 1 or > 10000 || Pages is < 1 or > 16384 ||
            Segments is < 1 or > 4096 || Rows is < 1 or > 2000000 || Bytes is < 1 or > 2147483648 ||
            Seconds is < 1 or > 3600 || Lease is < 1 or > 300 || Attempts is < 1 or > 10)
            throw new InvalidDataException("Budget");
    }
}

public record Domain(long First, long Last, long[]? Keys = null);
public record Plan(string Instance, int Company, int TaskVersion, int ConfigVersion, int Revision,
    Dictionary<string, Domain> Scope, Limits Limits)
{
    public static ObjectProfile[] Catalog()
    {
        using var input = typeof(Batch).Assembly.GetManifestResourceStream("HWJY.Collector.Core.catalog.json")!;
        var groups = JsonSerializer.Deserialize<Dictionary<string, ObjectProfile[]>>(input, JsonSerializerOptions.Web)!;
        return groups.Values.SelectMany(x => x).Select((t, i) => t with { Id = i + 1 }).ToArray();
    }

    internal SourceProfile Profile(ObjectProfile[] tables) =>
        new("Nanda", Instance, Company, "hwjy_g103_source", tables, ConfigVersion, Limits.Page, 30, 0, "ConsistentKeyset");

    public string Fingerprint => Digests.Hash(JsonSerializer.Serialize(new { TaskVersion, ConfigVersion, Limits, Boundary }));
    public string Boundary => Digests.Hash(JsonSerializer.Serialize(new
    {
        Instance,
        Company,
        Revision,
        Scope = Scope.OrderBy(x => x.Key, StringComparer.Ordinal),
        Tables = Catalog()
    }));

    internal IEnumerable<Part> Parts()
    {
        Limits.Check();
        var tables = Catalog();
        if (!Guid.TryParseExact(Instance, "D", out _) || Company < 1 || TaskVersion < 1 || ConfigVersion < 1 ||
           Revision < 1 || tables.Length != 40 || Scope.Count != 40) throw new InvalidDataException("Scope");
        var profile = Profile(tables);
        int number = 0;
        foreach (var t in tables)
        {
            if (!Scope.TryGetValue(t.Name, out var d) || d.First < int.MinValue || d.Last > uint.MaxValue || d.Last < d.First ||
               (t.Name == "Company" && (d.First != Company || d.Last != Company))) throw new InvalidDataException("Scope");
            if (t.Scope == "roster" || t.Name == "User")
            {
                var grant = new ApprovedKeys(profile.Alias, Instance, Company, profile.Database, new() { [t.Id] = d.Keys ?? [] });
                var ids = grant.Allowed(profile, t);
                if (ids[0] < d.First || ids[^1] > d.Last) throw new InvalidDataException("Roster");
                foreach (var set in ids.Chunk(Math.Min(32, Limits.Width)))
                    yield return new Part(++number, t, set[0], set[^1], set);
            }
            else
            {
                if (d.Keys != null) throw new InvalidDataException("Roster");
                for (long lo = d.First; lo <= d.Last; lo += Limits.Width)
                {
                    if (number >= Limits.Segments) throw new InvalidDataException("Segments");
                    yield return new Part(++number, t, lo, Math.Min(lo + Limits.Width - 1, d.Last), null);
                }
            }
            if (number > Limits.Segments) throw new InvalidDataException("Segments");
        }
    }
}

internal record Part(int Number, ObjectProfile Table, long Low, long High, long[]? Keys);
internal record Slice(int Number, int Page, long Last, Batch Data);
public record Receipt(long Run, long Prior, int Segments, int Pages, int Rows, long Bytes, string Digest, bool Reconciled);
