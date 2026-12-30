#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HWJY.Collector.Core;
using HWJY.Collector.Local;
using HWJY.Collector.Nanda;
using HWJY.Data;
using MySqlConnector;
using Xunit;
using Xunit.Abstractions;

namespace ZhonTai.Admin.Tests.G1;

public sealed class LabFactAttribute : FactAttribute
{
    public LabFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("HWJY_G1_INTEGRATION") != "isolated-lab")
            Skip = "Explicit tools/g1/Run.ps1 -Lab -EnableLocalMock -Action Test required";
    }
}

[CollectionDefinition("G1 isolated lab", DisableParallelization = true)]
public sealed class LabCollection { }

[Collection("G1 isolated lab"), Trait("G1", "MySql")]
public sealed partial class LabTests : IDisposable
{
    private readonly LocalTarget target = new();
    private readonly ITestOutputHelper log;
    private readonly LocalData data;
    private readonly PublishedReader published;
    private readonly Projector governance;
    private readonly Queries query;
    private readonly Actor actor;
    private readonly MySqlConnection exclusive;
    private const string Product = "product", Activity = "activity", Synthetic = "synthetic";

    public LabTests(ITestOutputHelper output)
    {
        log = output;
        if (!target.IsLab || Environment.GetEnvironmentVariable("HWJY_G1_INTEGRATION") != "isolated-lab")
            throw new InvalidOperationException("Lab only");
        data = new LocalData(target);
        exclusive = target.Open(target.Settings.Ods, "g1_migrate");
        using var locked = new MySqlCommand("SELECT GET_LOCK('G1-02-test-suite',0)", exclusive);
        if (Convert.ToInt32(locked.ExecuteScalar()) != 1) throw new InvalidOperationException("Concurrent fixture");
        actor = new Actor(726122800002001L, 0, data.Settings.Org);
        query = new Queries(data, actor);
        published = new PublishedReader(data);
        governance = new Projector(data);
        governance.Drain();
    }

    public void Dispose()
    {
        using var release = new MySqlCommand("SELECT RELEASE_LOCK('G1-02-test-suite')", exclusive);
        release.ExecuteScalar();
        exclusive.Dispose();
        data.Dispose();
    }

    private Sql Ods() => new(target.Open(data.Settings.Ods, "g1_migrate"));
    private Sql Main() => new(target.Open(data.Settings.Main, "g1_migrate"));
    private Sql Source(string alias) => new(target.Open(target.Source(alias).Database, "g1_test"));
    private NandaStore Store(string alias) => new(() => target.Open(data.Settings.Ods, "g1_" + alias + "_agent"));
    private static string Job() => "lab-" + Guid.NewGuid().ToString("N");

    // MySQL 5.7 may reuse an AUTO_INCREMENT value after restart if the inserted row was removed.
    private int FreshId(Sql source, string alias, string table)
    {
        var input = target.Source(alias).Objects.Single(x => x.Name == table);
        using var history = data.Ods();
        long previous = history.Number("""
            SELECT COALESCE(MAX(CAST(SUBSTRING_INDEX(source_key,':',-1) AS SIGNED)),0)
            FROM v_nd_history WHERE source_object_id=@p0
            """, input.Id);
        long existing = source.Number($"SELECT COALESCE(MAX(id),0) FROM `{input.Name}`");
        return checked((int)Math.Max(previous, existing) + 1);
    }

    private long Schedule(string alias, string key)
    {
        using var main = data.Main();
        using var db = new Sql(target.Open(data.Settings.Ods, "g1_center"));
        return db.Number("CALL sp_nd_schedule(@p0,@p1,@p2)", target.Source(alias).Instance, key, Projector.Revision(main));
    }
    private Task<ISnapshot> Snapshot(string alias, CancellationToken ct = default)
    {
        var profile = target.Source(alias);
        return NandaSnapshot.Open(target.Open(profile.Database, "g1_" + alias + "_read"), profile, ct);
    }
    private Task<long> Collect(string alias, string key, IAgentStore? store = null)
        => new CollectionRunner(target.Source(alias), store ?? Store(alias), ct => Snapshot(alias, ct)).Run(key, default);

    private async Task<long> Publish(string alias, bool drain = true)
    {
        var key = Job();
        var round = Schedule(alias, key);
        Assert.Equal(round, await Collect(alias, key));
        if (drain) governance.Drain();
        return round;
    }

    private async Task<Batch> FirstPage(string alias)
    {
        await using var snapshot = await Snapshot(alias);
        var table = target.Source(alias).Objects.First();
        await snapshot.Inspect(table, default);
        await foreach (var batch in snapshot.Read(table, default)) return batch;
        throw new InvalidDataException("Missing first page");
    }

    // Faults occur at real database boundaries. All operations use the same SQL as the agent.
    private sealed class Interrupted(IAgentStore store, int stopAfter = 0, bool lostResponse = false, bool rejectWinner = false) : IAgentStore
    {
        public int Staged { get; private set; }
        public int Published { get; private set; }
        public Task<Grant> Claim(string job, CancellationToken ct) => store.Claim(job, ct);
        public Task Renew(Grant grant, CancellationToken ct) => store.Renew(grant, ct);
        public Task Fail(Grant grant, string reason, CancellationToken ct) => store.Fail(grant, reason, ct);
        public async Task<long> Stage(Grant grant, long id, int seq, Batch batch, CancellationToken ct)
        {
            if (rejectWinner && grant.Runs.Single(r => r.Id == id).Name == "Winner")
            {
                // Only corrupt this in-flight copy. The real procedure must reject it and roll back the batch.
                var payload = System.Text.Json.Nodes.JsonNode.Parse(batch.Rows[^1])!;
                payload["v"]!["company_id"] = 0;
                batch = new Batch([.. batch.Rows.SkipLast(1), payload.ToJsonString()]);
            }
            var result = await store.Stage(grant, id, seq, batch, ct);
            if (++Staged == stopAfter) throw new IOException("Lab snapshot lost");
            return result;
        }
        public async Task Publish(Grant grant, List<Manifest> manifest, CancellationToken ct)
        {
            await store.Publish(grant, manifest, ct);
            Published++;
            if (lostResponse) throw new IOException("Lab response lost after commit");
        }
    }
}
