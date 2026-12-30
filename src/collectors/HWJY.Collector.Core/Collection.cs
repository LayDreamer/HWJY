using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace HWJY.Collector.Core;

public record ReadBudget(int Rows=10000, int BatchBytes=2097152, long WriteBytes=67108864, int MaxBatches=4096, int Concurrency=1);
public record ObjectProfile(long Id, string Name, string Pk, string Scope, string Time, string[] Fields,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    Dictionary<string, string[]>? Columns = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    ReadBudget? Budget = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public ReadBudget Limits => Budget ?? new();
}
public record SourceProfile(string Alias, string Instance, int Company, string Database, ObjectProfile[] Objects,
    int ProfileVersion, int Page, int Timeout, int Retries, string Strategy)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Fingerprint => Digests.Hash(JsonSerializer.Serialize(this));
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Boundary {get;init;}
}
public record Claim(long Id, long Round, int Attempt, long Token, string State, string Name, string Schema, int Version,
    string Scope, string Instance, string Database, int? Rows, string Config);
public record Grant(string Worker, string Snapshot, List<Claim> Runs)
{
    public Claim Leader => Runs[0];
}
public record Batch(string[] Rows)
{
    public string Digest => Digests.Combine(Rows.Select(Digests.Hash));
}
public record Manifest(long Id, int Rows, int Batches, string Digest, string Schema);
public static class Digests
{
    public static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    public static string Combine(IEnumerable<string> hashes) => Hash(string.Concat(hashes));
}
public interface ISnapshot : IAsyncDisposable
{
    Task<(string Schema, int Count)> Inspect(ObjectProfile table, CancellationToken ct);
    IAsyncEnumerable<Batch> Read(ObjectProfile table, CancellationToken ct);
    Task Verify(CancellationToken ct);
}
public interface IAgentStore
{
    Task<Grant> Claim(string schedule, CancellationToken ct);
    Task Renew(Grant grant, CancellationToken ct);
    Task<long> Stage(Grant grant, long id, int sequence, Batch batch, CancellationToken ct);
    Task Publish(Grant grant, List<Manifest> manifest, CancellationToken ct);
    Task Fail(Grant grant, string code, CancellationToken ct);
}

public sealed class CollectionRunner(SourceProfile profile, IAgentStore store, Func<CancellationToken, Task<ISnapshot>> open,
    Func<Exception, bool>? transient = null, Action<string>? probe=null)
{
    public async Task<long> Run(string schedule, CancellationToken ct)
    {
        for (var retry = 0; ; retry++)
        {
            try { return await Once(schedule, ct); }
            catch (Exception ex) when (retry < profile.Retries && transient?.Invoke(ex) == true)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(300 * (1 << retry)), ct);
            }
        }
    }

    private async Task<long> Once(string schedule, CancellationToken ct)
    {
        var grant = await store.Claim(schedule, ct);
        var leader = grant.Leader;
        if (grant.Runs.Count != profile.Objects.Length || grant.Runs.Any(r => r.Instance != profile.Instance ||
            r.Database != profile.Database || r.Scope != profile.Company.ToString() || r.Version != profile.ProfileVersion ||
            r.Config != profile.Fingerprint || r.Round != leader.Round || r.Attempt != leader.Attempt || r.Token != leader.Token))
            throw new InvalidDataException("G1.Profile");
        if (grant.Runs.All(x => x.State == "Published"))
        {
            Console.WriteLine($"Reconciled {profile.Instance} round={leader.Round} rows={grant.Runs.Sum(x => x.Rows)}");
            return leader.Round;
        }
        var phase = "Source";
        try
        {
            await using var snapshot = await open(ct);
            List<Manifest> manifests = [];
            foreach (var table in profile.Objects)
            {
                var run = grant.Runs.Single(x => x.Name == table.Name && x.State == "Running");
                await store.Renew(grant, ct);
                phase = "Schema";
                var (schema, count) = await snapshot.Inspect(table, ct);
                if (schema != run.Schema) throw new InvalidDataException("G1.Schema");
                var limit = table.Limits;
                if (limit.Concurrency!=1 || count<0 || count>limit.Rows || limit.MaxBatches>16384 ||
                    (count+profile.Page-1L)/profile.Page>limit.MaxBatches) throw new InvalidDataException("G1.Budget");
                long written=0;
                List<string> hashes = [];
                int rows = 0;
                phase = "Source";
                await foreach (var batch in snapshot.Read(table, ct))
                {
                    probe?.Invoke("reading");
                    await store.Renew(grant, ct);
                    phase = "Batch";
                    var bytes = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(batch.Rows));
                    if (batch.Rows.Length is 0 || batch.Rows.Length>profile.Page || bytes>limit.BatchBytes ||
                        (written+=bytes)>limit.WriteBytes || hashes.Count>=limit.MaxBatches || rows+batch.Rows.Length>count)
                        throw new InvalidDataException("G1.Budget");
                    await store.Stage(grant, run.Id, hashes.Count + 1, batch, ct);
                    probe?.Invoke("staged");
                    hashes.Add(batch.Digest);
                    rows += batch.Rows.Length;
                    Console.WriteLine($"{profile.Instance}/{table.Name} run={run.Id} attempt={run.Attempt} batch={hashes.Count} rows={batch.Rows.Length}");
                    phase = "Source";
                }
                if (count != rows || hashes.Count!=(count+profile.Page-1L)/profile.Page) throw new InvalidDataException("G1.Count");
                manifests.Add(new(run.Id, rows, hashes.Count, Digests.Combine(hashes), schema));
            }
            phase = "Snapshot";
            await store.Renew(grant, ct);
            await snapshot.Verify(ct);
            phase = "Publish";
            ct.ThrowIfCancellationRequested();
            probe?.Invoke("before-publish");
            await store.Publish(grant, manifests, ct);
            probe?.Invoke("after-publish");
            Console.WriteLine($"Published {profile.Instance} round={leader.Round} objects={manifests.Count} rows={manifests.Sum(x => x.Rows)}");
            return leader.Round;
        }
        catch
        {
            // A committed publication is protected by the same fence. Reclaim reconciles ambiguous responses.
            try { await store.Fail(grant, ct.IsCancellationRequested ? "Interrupted" : phase, CancellationToken.None); }
            catch (Exception) { Console.Error.WriteLine("G1.FailureAckUnavailable"); }
            throw;
        }
    }
}
