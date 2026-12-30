using System.Text.Json;
using HWJY.Collector.Core;
using MySqlConnector;

namespace HWJY.Collector.Nanda;

public sealed class NandaStore(Func<MySqlConnection> connect, Func<Grant,CancellationToken,Task>? authorize=null) : IAgentStore
{
    private static MySqlCommand Call(MySqlConnection db, string action, params object[] values)
    {
        var cmd = db.CreateCommand();
        var args = values.Select((v, i) => cmd.Parameters.AddWithValue("@p" + i, v).ParameterName).ToArray();
        cmd.CommandText = $"CALL sp_nd_{action}({string.Join(',', args)})";
        return cmd;
    }
    public async Task<Grant> Claim(string schedule, CancellationToken ct)
    {
        string worker = Guid.NewGuid().ToString("N"), snap = Guid.NewGuid().ToString("N");
        await using var db = connect();
        await using var cmd = Call(db, "claim", schedule, worker, snap);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        List<Claim> runs = [];
        while (await r.ReadAsync(ct))
            runs.Add(new(r.GetInt64(0), r.GetInt64(1), r.GetInt32(2), r.GetInt64(3), r.GetString(4),
                r.GetString(5), r.GetString(6), r.GetInt32(7), r.GetString(8), r.GetString(9), r.GetString(10),
                r.IsDBNull(11) ? null : r.GetInt32(11), r.GetString(12)));
        return new(worker, snap, runs);
    }
    private async Task<long> Execute(Grant g, string action, CancellationToken ct, params object[] args)
    {
        await using var db = connect();
        await using var cmd = Call(db, action, [g.Leader.Round, g.Worker, g.Leader.Token, g.Leader.Attempt, g.Snapshot, .. args]);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
    }
    public Task Renew(Grant g, CancellationToken ct) => Execute(g, "renew", ct);
    public Task<long> Stage(Grant g, long id, int seq, Batch batch, CancellationToken ct) =>
        Execute(g, "stage", ct, id, seq, JsonSerializer.Serialize(batch.Rows), batch.Digest);
    public async Task Publish(Grant g, List<Manifest> manifest, CancellationToken ct)
    {
        if(authorize!=null) await authorize(g,ct);
        await Execute(g, "publish", ct, JsonSerializer.Serialize(manifest, JsonSerializerOptions.Web));
    }
    public Task Fail(Grant g, string code, CancellationToken ct) => Execute(g, "fail", ct, code);
}
