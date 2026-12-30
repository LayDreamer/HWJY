#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using HWJY.Data;
using HWJY.Data.Contracts;
using Xunit;

namespace ZhonTai.Admin.Tests.G1;

public sealed partial class LabTests
{
    [LabFact]
    public async Task T45_T46_PublishReusesEarlierObservationsAndNoDuplicateIssues()
    {
        var first = await Publish(Product);
        var prior = query.Issues(Product, first.ToString(), 1, 100);
        var next = await Publish(Product);
        var later = query.Issues(Product, next.ToString(), 1, 100);
        Assert.Equal(8, prior.Total);
        Assert.Equal(8, later.Total);
        Assert.Equal(prior.Items.Select(x => x.Observation).Order(), later.Items.Select(x => x.Observation).Order());
        foreach (var issue in later.Items)
        {
            Assert.NotNull(issue.Observation);
            Assert.NotNull(issue.Origin);
            Assert.Equal(next.ToString(), issue.Version);
            Assert.True(long.Parse(issue.Origin!) < next);
            Assert.Equal(13, query.Raw(Product, issue.Version, issue.Observation!).Count);
        }
        using var db = data.Main();
        var count = db.Number("SELECT COUNT(*) FROM dq_issue");
        Assert.Equal(0, governance.Drain());
        Assert.Equal(count, db.Number("SELECT COUNT(*) FROM dq_issue"));
        Assert.Equal(0, db.Number("SELECT COUNT(*) FROM (SELECT issue_key FROM dq_issue GROUP BY issue_key HAVING COUNT(*)>1) duplicates"));
        log.WriteLine("T45-T46 rounds {0} and {1}: same 8 earlier observations, 8 issues each, repeated drain added 0", first, next);
    }

    private async Task Expire(Work w)
    {
        using var ods = Ods();
        Assert.Equal(1, ods.Write("""
            UPDATE int_projection_work SET lease_until=UTC_TIMESTAMP(6)+INTERVAL 100000 MICROSECOND
            WHERE id=@p0 AND fencing_token=@p1 AND state='Running'
            """, w.Id, w.Token));
        await Task.Delay(200);
    }

    [LabFact]
    public async Task T47_MainCommitThenLostAckOnlyReconciles()
    {
        var round = await Publish(Product, false);
        var work = governance.Claim()!;
        Assert.Equal(round, work.Round);
        var first = governance.Apply(work);
        Assert.True(first.Visible && !first.Repeated);
        using var db = data.Main();
        var issues = db.Number("SELECT COUNT(*) FROM dq_issue WHERE detected_scope_version_id=@p0", round);
        Assert.Equal(8, issues);
        await Expire(work);
        var retry = governance.Claim()!;
        Assert.Equal(work.Id, retry.Id);
        Assert.True(retry.Token > work.Token);
        Assert.Equal("G1.WorkFenced", Assert.Throws<InvalidOperationException>(() => governance.Confirm(work)).Message);
        var result = governance.Apply(retry);
        Assert.True(result.Repeated && result.Visible);
        governance.Confirm(retry);
        Assert.Equal(1, db.Number("SELECT COUNT(*) FROM std_projection_applied WHERE scope_version_id=@p0", round));
        Assert.Equal(issues, db.Number("SELECT COUNT(*) FROM dq_issue WHERE detected_scope_version_id=@p0", round));
        Assert.Equal(0, governance.Drain());
        log.WriteLine("T47 round {0} commit, lost ack, reclaimed. One completion, 8 issues, second delivery ackOnly=true", round);
    }

    [LabFact]
    public async Task T48_OldMappingCannotOverrideNewReplay()
    {
        var round = await Publish(Product, false);
        var old = governance.Claim()!;
        Assert.Equal(round, old.Round);
        var newer = Change(Input("bind"));
        var result = governance.Apply(old);
        Assert.False(result.Visible);
        Assert.Equal("Superseded", result.Result);
        governance.Confirm(old, result.Result);
        using var main = data.Main();
        Assert.Equal(long.Parse(newer.Version), main.Number("SELECT mapping_version FROM std_projection_applied WHERE scope_version_id=@p0 AND visible=1", round));
        Assert.Equal(1, main.Number("SELECT COUNT(*) FROM std_projection_applied WHERE scope_version_id=@p0 AND visible=0 AND mapping_version=@p1", round, old.Mapping));
        Assert.Equal(8, main.Number("SELECT COUNT(*) FROM dq_issue WHERE detected_scope_version_id=@p0", round));
        Assert.Equal(round, published.Current(Product)!.Round);
        Assert.Equal(2, query.Detail(newer.ProductId).Sources.Count);
        log.WriteLine("T48 round {0} replay V{1} visible, late V{2} Superseded, no duplicate issues", round, newer.Version, old.Mapping);
    }

    [LabFact]
    public async Task T49_ExpiredWorkAndMainLeaseAreFenced()
    {
        await Publish(Product, false);
        var old = governance.Claim()!;
        var lease = governance.Acquire();
        Assert.Equal("G1.Busy", Assert.Throws<InvalidOperationException>(() => governance.Acquire()).Message);
        using var main = Main();
        Assert.Equal(1, main.Write("UPDATE pub_worker_lease SET expires_at=UTC_TIMESTAMP(6)+INTERVAL 100000 MICROSECOND WHERE holder_id=@p0", lease.Holder));
        await Expire(old);
        var next = governance.Acquire();
        try
        {
            Assert.True(next.Token > lease.Token);
            Assert.Equal("G1.MainFenced", Assert.Throws<InvalidOperationException>(() => data.Transact(db => { Projector.Fence(db, lease); return true; })).Message);
            governance.Release(lease);
            Assert.True(data.Transact(db => { Projector.Fence(db, next); return true; }));
        }
        finally { governance.Release(next); }
        var fresh = governance.Claim()!;
        Assert.True(fresh.Token > old.Token);
        Assert.Equal("G1.WorkFenced", Assert.Throws<InvalidOperationException>(() => governance.Apply(old)).Message);
        Assert.Equal("G1.WorkFenced", Assert.Throws<InvalidOperationException>(() => governance.Confirm(old)).Message);
        Assert.True(governance.Apply(fresh).Visible);
        governance.Confirm(fresh);
        Assert.Equal("G1.WorkFenced", Assert.Throws<InvalidOperationException>(() => governance.Apply(old)).Message);
        log.WriteLine("T49 stale lease cannot fence or release new owner. Stale work cannot apply or confirm before or after completion");
    }

    [LabFact]
    public async Task AuditRequiresSeparateReviewerAndIsReplaySafe()
    {
        var version = await Publish(Product);
        var item = query.Issues(Product, version.ToString(), 1, 10).Items.First();
        var service = new MappingService(data, actor);
        var handle = new AuditInput(item.Id, "handle", "本机处理依据");
        var key = Guid.NewGuid();
        Assert.Equal(item.Id, service.Resolve(handle, key));
        Assert.Equal(item.Id, service.Resolve(handle, key));
        Assert.Equal("G1.Conflict", Assert.Throws<InvalidOperationException>(() => service.Resolve(handle with { Evidence = "其他依据" }, key)).Message);
        var review = new AuditInput(item.Id, "review", "本机独立复核依据");
        Assert.Equal("G1.Stale", Assert.Throws<InvalidOperationException>(() => service.Resolve(review, Guid.NewGuid())).Message);
        var reviewer = new MappingService(data, actor with { User = 726122800002002L });
        var reviewKey = Guid.NewGuid();
        Assert.Equal(item.Id, reviewer.Resolve(review, reviewKey));
        Assert.Equal(item.Id, reviewer.Resolve(review, reviewKey));
        var result = query.Issue(Product, item.Id);
        Assert.Equal("Reviewed", result.State);
        Assert.NotEqual(result.Handler, result.Reviewer);
        Assert.Equal(handle.Evidence, result.Evidence);
        Assert.Equal(review.Evidence, result.ReviewEvidence);
        log.WriteLine("audit handled, same user denied, second user reviewed once, replay verified");
    }
}
