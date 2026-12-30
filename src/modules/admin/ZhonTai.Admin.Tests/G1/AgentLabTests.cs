#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using HWJY.Collector.Core;
using HWJY.Data;
using MySqlConnector;
using Xunit;

namespace ZhonTai.Admin.Tests.G1;

public sealed partial class LabTests
{
    private static async Task Rejected(Func<Task> act, string reason)
    {
        var ex = await Assert.ThrowsAsync<MySqlException>(act);
        Assert.Equal(1644, ex.Number);
        Assert.Equal("G1." + reason, ex.Message);
    }

    [LabFact]
    public void T59_ProveEndpointAndAccountBeforeUse()
    {
        using var valid = target.Open(data.Settings.Ods, "g1_work");
        target.Verify(valid, data.Settings.Ods, "g1_work");
        Assert.Equal("G1.Identity", Assert.Throws<InvalidOperationException>(() =>
            target.Verify(valid, data.Settings.Main, "g1_work")).Message);
        Assert.Equal("G1.Identity", Assert.Throws<InvalidOperationException>(() =>
            target.Verify(valid, data.Settings.Ods, "g1_center")).Message);
        Assert.Equal("G1.Database", Assert.Throws<InvalidOperationException>(() =>
            target.Connection("not-approved", "g1_work")).Message);
        log.WriteLine("T59 correct local identity accepted, wrong endpoint/account and unlisted database denied");
    }

    [LabFact]
    public async Task T03_ReadOnlySourceAndProcessOnlyAgent()
    {
        foreach (var alias in new[] { Product, Activity })
        {
            string account = "g1_" + alias + "_agent";
            using var agent = new Sql(target.Open(data.Settings.Ods, account));
            using var read = new Sql(target.Open(target.Source(alias).Database, "g1_" + alias + "_read"));
            using var api = data.Ods();
            using var main = data.Main();
            void Denied(Sql connection, string sql)
            {
                var e = Assert.Throws<MySqlException>(() => connection.Write(sql));
                Assert.Contains(e.Number, new[] { 1044, 1142, 1143, 1370 });
            }
            Denied(read, "UPDATE Product SET company_id=company_id WHERE 1=0");
            Denied(read, "SELECT 1 FROM " + target.Source(alias == Product ? Activity : Product).Database + ".Product LIMIT 0");
            Denied(agent, "SELECT 1 FROM int_run LIMIT 0");
            Denied(agent, "UPDATE int_checkpoint SET fencing_token=0 WHERE 1=0");
            Denied(agent, "DELETE FROM ods_stage WHERE 1=0");
            Denied(agent, "CREATE TEMPORARY TABLE g1_denied_probe(id BIGINT)");
            Denied(agent, "CALL sp_nd_schedule('no-source','no-job',0)");
            Denied(api, "SELECT 1 FROM ods_stage LIMIT 0");
            Denied(main, "SELECT Password FROM base_user LIMIT 0");
            var other = alias == Product ? Activity : Product;
            var otherKey = Job();
            Schedule(other, otherKey);
            await Rejected(() => Store(alias).Claim(otherKey, default), "NotScheduled");
            await Collect(other, otherKey);
            governance.Drain();
            Assert.Contains(Assert.Throws<MySqlException>(() => target.Open(data.Settings.Main, account)).Number, new[] { 1044, 1045 });
            log.WriteLine("{0} denied source UPDATE, other source, table DML, DDL, schedule, main. Query denied stage and password.", alias);
        }
    }

    [LabFact]
    public async Task T04_T07_DuplicateSchedulingAndResponseLostAfterCommit()
    {
        var key = Job();
        var ids = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(() => Schedule(Product, key))));
        Assert.Single(ids.Distinct());
        var interceptor = new Interrupted(Store(Product), lostResponse: true);
        await Assert.ThrowsAsync<IOException>(() => Collect(Product, key, interceptor));
        Assert.Equal(ids[0], Schedule(Product, key));
        Assert.Equal(ids[0], await Collect(Product, key, interceptor));
        Assert.Equal(1, interceptor.Published);
        Assert.Equal(3, interceptor.Staged);
        using var ods = Ods();
        Assert.Equal(1, ods.Number("SELECT COUNT(*) FROM int_run WHERE round_id=@p0 AND attempt_no=1 AND state='Published'", ids[0]));
        Assert.Equal(1, ods.Number("SELECT COUNT(*) FROM int_projection_work WHERE scope_version_id=@p0", ids[0]));
        governance.Drain();
        Assert.Equal(ids[0], published.Current(Product)!.Round);
        log.WriteLine("round {0}, three concurrent schedules, one commit, three stages, reconciled without writing", ids[0]);
    }

    [LabFact]
    public async Task T05_T06_RetransmitOrRejectAndRejectPartialManifest()
    {
        var key = Job();
        var id = Schedule(Product, key);
        var store = Store(Product);
        var claim = await store.Claim(key, default);
        var batch = await FirstPage(Product);
        try
        {
            var first = await store.Stage(claim, id, 1, batch, default);
            Assert.Equal(first, await store.Stage(claim, id, 1, batch, default));
            await Rejected(() => store.Stage(claim, id, 1, new Batch([.. batch.Rows.Reverse()]), default), "Conflict");
            var tampered = System.Text.Json.Nodes.JsonNode.Parse(batch.Rows[0])!;
            tampered["v"]!["company_id"] = 0;
            await Rejected(() => store.Stage(claim, id, 2, new Batch([tampered.ToJsonString()]), default), "Payload");
            tampered["v"]!["company_id"] = target.Source(Product).Company;
            tampered["t"]!["pcode"] = "int(11)";
            await Rejected(() => store.Stage(claim, id, 2, new Batch([tampered.ToJsonString()]), default), "Payload");
            await Rejected(() => store.Publish(claim, [new Manifest(id, 293, 3, batch.Digest, claim.Leader.Schema)], default), "Manifest");
            using var db = Ods();
            Assert.Equal(1, db.Number("SELECT COUNT(*) FROM ods_batch WHERE run_id=@p0", id));
            Assert.Equal(0, db.Number("SELECT COUNT(*) FROM ods_observation WHERE scope_version_id=@p0", id));
            Assert.Equal(0, db.Number("SELECT COUNT(*) FROM int_projection_work WHERE scope_version_id=@p0", id));
            Assert.Equal(0, db.Number("SELECT COUNT(*) FROM int_checkpoint WHERE scope_version_id=@p0", id));
            log.WriteLine("run {0}, batch {1} stable, different bytes and partial manifest rejected", id, first);
        }
        finally { await store.Fail(claim, "Batch", default); }
        await Collect(Product, key);
        governance.Drain();
    }

    [LabFact]
    public async Task T08_StaleLeaseCannotRenewStagePublishOrFail()
    {
        var key = Job();
        var id = Schedule(Product, key);
        var store = Store(Product);
        var old = await store.Claim(key, default);
        var batch = await FirstPage(Product);
        await store.Stage(old, id, 1, batch, default);
        await Rejected(() => store.Claim(key, default), "Busy");
        using var db = Ods();
        Assert.Equal(1, db.Write("UPDATE int_checkpoint SET lease_until=UTC_TIMESTAMP(6)+INTERVAL 100000 MICROSECOND WHERE holder_id=@p0", old.Worker));
        await Task.Delay(200);
        var fresh = await store.Claim(key, default);
        try
        {
            Assert.True(fresh.Leader.Token > old.Leader.Token);
            Assert.Equal(old.Leader.Attempt + 1, fresh.Leader.Attempt);
            await Rejected(() => store.Renew(old, default), "Fenced");
            await Rejected(() => store.Stage(old, id, 1, batch, default), "Fenced");
            await Rejected(() => store.Publish(old, [], default), "Fenced");
            await Rejected(() => store.Fail(old, "Interrupted", default), "Fenced");
            await store.Renew(fresh, default);
            Assert.Equal(1, db.Number("SELECT COUNT(*) FROM ods_batch WHERE run_id=@p0 AND state='Isolated'", id));
            log.WriteLine("run {0}, busy and four stale operations rejected, new worker renewed", id);
        }
        finally { await store.Fail(fresh, "Interrupted", default); }
        await Collect(Product, key);
        governance.Drain();
    }

    [LabFact]
    public Task T09_T10_T11_T12_T13_ProductInterruptedAndFullyRescanned() => InterruptAndRecover(Product, 1, [100, 100, 93]);

    [LabFact]
    public Task Synthetic1000_IndependentTwoBatchInterruption() => InterruptAndRecover(Synthetic, 1, [500, 500]);

    [LabFact]
    public Task T34_T35_T36_LastTableInterruptedAndMixedInputsDenied() => InterruptAndRecover(Activity, 9, [1, 1, 1, 5, 1, 1, 1, 1, 2, 2]);

    [LabFact]
    public async Task T34_T35_WinnerStageFailsInsideMySqlAndWholeRoundIsRescanned()
    {
        var previous = published.Current(Activity);
        var key = Job();
        var round = Schedule(Activity, key);
        var fault = new Interrupted(Store(Activity), rejectWinner: true);
        await Rejected(() => Collect(Activity, key, fault), "Payload");
        Assert.Equal(9, fault.Staged);
        Assert.Equal(0, fault.Published);
        using var db = Ods();
        Assert.Equal(10, db.Number("SELECT COUNT(*) FROM int_run WHERE round_id=@p0 AND state='Failed' AND error_code='Batch'", round));
        Assert.Equal(9, db.Number("""
            SELECT COUNT(*) FROM int_run r JOIN ods_batch b ON r.id=b.run_id
            WHERE r.round_id=@p0 AND b.state='Isolated' AND b.attempt_no=1
            """, round));
        Assert.Equal(0, db.Number("""
            SELECT COUNT(*) FROM int_run r JOIN int_source_object s ON r.source_object_id=s.id
            JOIN ods_stage t ON r.id=t.run_id WHERE r.round_id=@p0 AND s.object_name='Winner'
            """, round));
        Assert.Equal(0, db.Number("SELECT COUNT(*) FROM int_projection_work WHERE scope_version_id=@p0", round));
        Assert.Equal(0, query.Trace(new(Round: round.ToString())).Total);
        Assert.Equal(previous?.Round, published.Current(Activity)?.Round);
        Assert.Equal(round, await Collect(Activity, key));
        Assert.Equal(10, db.Number("SELECT COUNT(*) FROM int_run WHERE round_id=@p0 AND state='Published' AND attempt_no=2", round));
        Assert.Equal(1, db.Number("SELECT COUNT(DISTINCT snapshot_id) FROM int_run WHERE round_id=@p0", round));
        Assert.Equal(previous?.Round, published.Current(Activity)?.Round);
        governance.Drain();
        Assert.Equal(round, published.Current(Activity)!.Round);
        Assert.Equal(Baseline, query.Trace(new()).Summary);
        log.WriteLine("T34-T35 Winner rejected in MySQL G1.Payload, 9 isolated batches, 0 Winner rows, 0 work. Previous {0} retained until all 10 inputs from attempt 2 in round {1} governed", previous?.Round, round);
    }

    private async Task InterruptAndRecover(string alias, int stop, int[] counts)
    {
        var previous = published.Current(alias);
        var key = Job();
        var round = Schedule(alias, key);
        var fault = new Interrupted(Store(alias), stop);
        await Assert.ThrowsAsync<IOException>(() => Collect(alias, key, fault));
        Assert.Equal(stop, fault.Staged);
        Assert.Equal(0, fault.Published);
        using var db = Ods();
        Assert.Equal(stop, db.Number("SELECT COUNT(*) FROM ods_batch b JOIN int_run r ON b.run_id=r.id WHERE r.round_id=@p0 AND b.state='Isolated'", round));
        Assert.Equal(0, db.Number("SELECT COUNT(*) FROM int_run WHERE round_id=@p0 AND state='Published'", round));
        Assert.Equal(0, db.Number("SELECT COUNT(*) FROM int_projection_work WHERE scope_version_id=@p0", round));
        Assert.Equal(0, db.Number("SELECT COUNT(*) FROM int_checkpoint WHERE scope_version_id IN (SELECT id FROM int_run WHERE round_id=@p0)", round));
        Assert.Null(published.Current(alias, round));
        Assert.Equal(previous?.Round, published.Current(alias)?.Round);
        Assert.Throws<InvalidDataException>(() => published.Restore(alias, round));
        Assert.Equal(round, await Collect(alias, key));
        Assert.Equal(round, await Collect(alias, key));
        var actual = db.Read("""
            SELECT b.row_count FROM int_run r JOIN ods_batch b ON b.run_id=r.id
            WHERE r.round_id=@p0 AND r.state='Published' AND b.state='Published' AND r.attempt_no=2 AND b.attempt_no=2
            ORDER BY r.source_object_id,b.batch_seq
            """, r => r.GetInt32(0), round);
        Assert.Equal(counts, actual);
        Assert.Equal(1, db.Number("SELECT COUNT(*) FROM int_projection_work WHERE scope_version_id=@p0", round));
        governance.Drain();
        var completed = published.Current(alias)!;
        Assert.Equal(round, completed.Round);
        Assert.Equal(counts.Sum(), completed.Tables.Values.Sum(r => r.Count));
        var next = await Publish(alias);
        Assert.Equal(0, db.Number("SELECT SUM(added+changed+absent) FROM int_run WHERE round_id=@p0", next));
        Assert.Equal(0, db.Number("SELECT COUNT(*) FROM ods_observation WHERE scope_version_id IN (SELECT id FROM int_run WHERE round_id=@p0)", next));
        Assert.Equal(counts.Sum(), published.Restore(alias, next).Tables.Values.Sum(r => r.Count));
        if (alias == Activity)
        {
            var mixed = published.Restore(alias, next).Inputs;
            mixed["Winner"] = completed.Inputs["Winner"];
            Assert.Equal("G1.Mixed", Assert.Throws<InvalidDataException>(() => published.Restore(alias, next, JsonSerializer.Serialize(mixed))).Message);
            Assert.Equal(10, completed.Inputs.Count);
            Assert.Equal(4, query.Trace(new(Round: round.ToString())).Summary.Quantity);
        }
        log.WriteLine("{0} round {1}, isolated after {2} batch(es), no partial visibility, attempt 2=[{3}], new round {4} delta=0",
            alias, round, stop, string.Join(",", actual), next);
    }
}
