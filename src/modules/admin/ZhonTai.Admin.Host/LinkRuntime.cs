using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HWJY.Marketing.Stocktake;
using HWJY.Marketing.Engagement;
using Hwjy.Messaging;
using Hwjy.Messaging.Contracts;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MySqlConnector;

// One immutable connection pool and polling loop per physical engagement database.
internal sealed class LinkRuntime : BackgroundService, ILinkDirectory
{
    private readonly ILogger<LinkRuntime> log;
    private readonly List<LinkPartition> partitions = new();
    public IReadOnlyList<LinkPartition> Partitions => partitions;
    // Old consumers are never silently routed to the first of several subjects.
    public IFreeSql Database => partitions.Single().Database;
    public IOutboxWriter Writer => partitions.Single().Writer;

    public LinkRuntime(ILogger<LinkRuntime> log)
    {
        this.log = log;
        try
        {
            Add("HWJY_LINK_");
            if (new[] { "PORT", "DB", "UUID" }.Any(k => Environment.GetEnvironmentVariable("HWJY_LINK2_" + k) != null))
                Add("HWJY_LINK2_");
        }
        catch { Dispose(); throw; }
    }

    private void Add(string prefix)
    {
        string Setting(string key) => Environment.GetEnvironmentVariable(prefix + key);
        if (!IntegrationService.Enabled || !Guid.TryParse(Setting("UUID"), out var uuid) || uuid == Guid.Empty ||
            !uint.TryParse(Setting("PORT"), out var port) || port is <46000 or >47000 ||
            string.IsNullOrWhiteSpace(Setting("DB")) || uuid == Guid.Parse(Environment.GetEnvironmentVariable("HWJY_A05_UUID")) ||
            partitions.Any(p => p.Uuid == uuid.ToString())) throw new InvalidOperationException("Link.Scope");
        var cs = new MySqlConnectionStringBuilder { Server="127.0.0.1", Port=port, Database="hwjy_i01",
            UserID="link_app", Password=Setting("DB"), SslMode=MySqlSslMode.Required, ConnectionTimeout=3 };
        var db = new FreeSql.FreeSqlBuilder().UseConnectionString(FreeSql.DataType.MySql, cs.ConnectionString)
            .UseAutoSyncStructure(false).Build();
        try
        {
            var row = db.Ado.ExecuteArray("""
                SELECT @@server_uuid,org,subject_id,binding FROM mkt_link_scope
                WHERE singleton=1 AND org>0 AND subject_id>0 AND DATABASE()='hwjy_i01'
                AND SUBSTRING_INDEX(CURRENT_USER(),'@',1)='link_app'
                """).Single();
            var queue = new MessageStore(db, new MessagingOptions { Enabled=true });
            var item = new LinkPartition(uuid.ToString(), Convert.ToInt64(row[1]), row[2].ToString(), row[3].ToString(), db, queue);
            if (row[0].ToString() != item.Uuid || partitions.Any(p => p.Org == item.Org && p.Subject == item.Subject))
                throw new InvalidOperationException("Link.DuplicateOrWrongInstance");
            partitions.Add(item);
        }
        catch { db.Dispose(); throw; }
    }

    protected override Task ExecuteAsync(CancellationToken token) =>
        Task.WhenAll(partitions.Select(p => Task.Run(() => Poll(p, token), token)));

    private async Task Poll(LinkPartition item, CancellationToken token)
    {
        var messages = new MessageStore(item.Database, new MessagingOptions { Enabled=true }) { Scope = new PlatformQueue(item) };
        var handler = new Projection();
        var owner = Guid.NewGuid().ToString("N");
        while (!token.IsCancellationRequested)
        {
            try
            {
                foreach (var job in messages.Claim(owner, 8))
                {
                    try { await messages.CompleteAsync(job, handler, token); }
                    catch (LeaseLostException) { /* scope revoked or lease superseded */ }
                    catch (ContentConflictException) { messages.Fail(job, Failure.Conflict); }
                    catch (System.Text.Json.JsonException) { messages.Fail(job, Failure.Format); }
                }
            }
            catch (Exception e) when (!token.IsCancellationRequested)
            {
                log.LogError("Link poll {Subject} failed {Kind}", item.Subject, e.GetType().Name);
                await Task.Delay(1500, token);
            }
            await Task.Delay(350, token);
        }
    }

    public override void Dispose()
    {
        base.Dispose();
        foreach (var partition in partitions) partition.Database.Dispose();
        partitions.Clear();
    }
}
