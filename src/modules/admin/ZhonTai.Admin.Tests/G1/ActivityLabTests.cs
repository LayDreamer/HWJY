#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using HWJY.Data.Contracts;
using Xunit;

namespace ZhonTai.Admin.Tests.G1;

public sealed partial class LabTests
{
    private static TraceSummary Baseline => new(1, 1, 1, 1, 4, 1, 4, 4, 2, 2, 2);

    [LabFact]
    public async Task T21_T22_T23_T24_T25_T26_T33_ActivityBaseline()
    {
        var pub = published.Current(Activity)!;
        await CompareSource(pub);
        Assert.Equal(10, pub.Tables.Count);
        Assert.Equal(16, pub.Tables.Values.Sum(t => t.Count));
        var sample = query.Products(Activity, null, null, null, null, 1, 10).Items.Single();
        Assert.Equal(10, sample.MissingFields.Length);
        Assert.Equal(7, query.Raw(Activity, sample.Version, sample.Observation).Count);
        var trace = query.Trace(new(Activity: "15"));
        Assert.Equal(Baseline, trace.Summary);
        var line = Assert.Single(trace.Items);
        Assert.Equal("finished", line.Status);
        Assert.Equal("950001", line.Sheet);
        Assert.Null(line.LineTime);
        Assert.StartsWith("2020-06-11", line.ProductTime);
        Assert.StartsWith("2025-02-14", line.Packed);
        Assert.StartsWith("2026-10-27", line.OutAt);
        Assert.Equal(4, line.Units.Count);
        Assert.Equal(10, line.Inputs.Count);
        Assert.Equal(4, line.Units.Select(u => u.Slot).Distinct().Count());
        Assert.All(line.Units, u => { Assert.Equal(1, u.CodeCount); Assert.Equal(1, u.SlotCount); Assert.Equal(line.Box, u.BoxId); });
        var scans = line.Units.Where(u => u.Scans.Count != 0).ToList();
        var candidates = line.Units.Where(u => u.Winners.Any(w => w.Eligible)).ToList();
        Assert.Equal(new[] { "U03", "U04" }, scans.Select(u => u.Position));
        Assert.Equal(scans.Select(u => u.Id), candidates.Select(u => u.Id));
        foreach (var unit in scans)
        {
            var scan = Assert.Single(unit.Scans);
            Assert.Equal("1", scan.Win);
            Assert.Equal(line.Product, scan.Product);
            Assert.Equal(line.Activity, scan.Activity);
            var winner = Assert.Single(unit.Winners);
            Assert.StartsWith("2026-10-31", scan.Time);
            Assert.StartsWith("2026-10-31", winner.Time);
            Assert.Equal(4, (DateTime.Parse(scan.Time!).Date - DateTime.Parse(line.OutAt!).Date).Days);
            Assert.Equal(4, (DateTime.Parse(winner.Time!).Date - DateTime.Parse(line.OutAt!).Date).Days);
            Assert.True(winner.Eligible && winner.PrizeType == "2" && winner.Status == "2" && winner.Deleted == "0");
            var slot = pub.Rows("CodeRelation").Single(r => r.SourceId == unit.Id).Field("acode");
            Assert.True(slot != null && pub.Rows("SailsScanLog").Single(x => x.SourceId == scan.Id).Field("code") == slot);
            Assert.True(pub.Rows("Winner").Single(x => x.SourceId == winner.Id).Field("code") == slot);
            Assert.Equal(1, query.Trace(new(Code: slot)).Total);
            Assert.Equal(0, query.Trace(new(Code: slot + " ")).Total);
        }
        Assert.Equal(0, query.Trace(new(Activity: "16")).Total);
        log.WriteLine("trace M0=1/1/1/1 M1=1 box,4 units,4 slots,quantity 4 M2=2(win=1) M3=2 both U03,U04 line time SQL NULL");
    }

    [LabFact]
    public async Task T27_T28_T29_T30_ExternalCaseScopeActivityAndManyEvents()
    {
        using var src = Source(Activity);
        var eventRow = src.Read("""
            SELECT s.id,s.code,p.id,p.code,s.company_id,s.awardSailsID,s.product_id FROM SailsScanLog s
            JOIN CodeRelation p ON BINARY p.acode=BINARY s.code ORDER BY s.id LIMIT 1
            """, r => (Id: r.GetInt32(0), Slot: r.GetString(1), Unit: r.GetInt32(2), External: r.GetString(3),
                Company: r.GetInt32(4), Activity: r.GetInt32(5), Product: r.GetInt32(6))).Single();
        var e = eventRow;
        void Reset()
        {
            src.Write("UPDATE SailsScanLog SET code=@p0,company_id=@p1,awardSailsID=@p2,product_id=@p3 WHERE id=@p4",
                e.Slot, e.Company, e.Activity, e.Product, e.Id);
            src.Write("UPDATE CodeRelation SET acode=@p0 WHERE id=@p1", e.Slot, e.Unit);
        }
        async Task NotJoined()
        {
            var round = await Publish(Activity);
            var trace = query.Trace(new(Round: round.ToString()));
            Assert.Equal(1, trace.Summary.Scans);
            Assert.Equal(4, trace.Summary.Quantity);
            Assert.Empty(trace.Items.Single().Units.Single(u => u.Id == e.Unit.ToString()).Scans);
        }
        long scan = 0, winner = 0;
        try
        {
            src.Write("UPDATE SailsScanLog SET code=@p0 WHERE id=@p1", e.External, e.Id);
            await NotJoined();
            src.Write("UPDATE CodeRelation SET acode='Lab-Slot-Aa' WHERE id=@p0", e.Unit);
            src.Write("UPDATE SailsScanLog SET code='lab-slot-aa' WHERE id=@p0", e.Id);
            Assert.Equal(1, src.Number("SELECT COUNT(*) FROM SailsScanLog s JOIN CodeRelation p ON s.code=p.acode WHERE s.id=@p0", e.Id));
            await NotJoined();
            Reset();
            src.Write("UPDATE SailsScanLog SET company_id=0 WHERE id=@p0", e.Id);
            await NotJoined();
            Reset();
            src.Write("UPDATE SailsScanLog SET awardSailsID=0 WHERE id=@p0", e.Id);
            await NotJoined();
            Reset();
            src.Write("UPDATE SailsScanLog SET product_id=0 WHERE id=@p0", e.Id);
            await NotJoined();
            Reset();
            var nextScan = FreshId(src, Activity, "SailsScanLog");
            var nextWinner = FreshId(src, Activity, "Winner");
            Assert.Equal(1, src.Write("""
                INSERT INTO SailsScanLog(id,company_id,code,win,create_time,awardSailsID,product_id)
                SELECT @p1,company_id,code,win,create_time,awardSailsID,product_id FROM SailsScanLog WHERE id=@p0
                """, e.Id, nextScan));
            scan = nextScan;
            Assert.Equal(1, src.Write("""
                INSERT INTO Winner(id,company_id,code,prize_type,win_date,status,`delete`)
                SELECT @p1,company_id,code,prize_type,win_date,status,`delete` FROM Winner WHERE BINARY code=BINARY @p0 LIMIT 1
                """, e.Slot, nextWinner));
            winner = nextWinner;
            await Publish(Activity);
            var trace = query.Trace(new());
            Assert.Equal(Baseline with { Scans = 3, Candidates = 3 }, trace.Summary);
            var unit = trace.Items.Single().Units.Single(u => u.Id == e.Unit.ToString());
            Assert.Equal(2, unit.Scans.Count);
            Assert.Equal(2, unit.Winners.Count);
            log.WriteLine("T27-T30 outer code, case only (SQL default would match), wrong company/activity/product denied; 3 scans, 3 candidates, quantity still 4");
        }
        finally
        {
            Reset();
            if (scan != 0) src.Write("DELETE FROM SailsScanLog WHERE id=@p0", scan);
            if (winner != 0) src.Write("DELETE FROM Winner WHERE id=@p0", winner);
            await Publish(Activity);
        }
        Assert.Equal(Baseline, query.Trace(new()).Summary);
    }

    [LabFact]
    public async Task T31_CompanySwitchAndOrphanPackagingAreQuarantined()
    {
        var baseline = published.Current(Activity)!;
        using var src = Source(Activity);
        var task = src.Read("SELECT id,company_id FROM PTask", r => (Id: r.GetInt32(0), Company: r.GetInt32(1))).Single();
        var unit = src.Read("SELECT id,parent_id FROM CodeRelation WHERE parent_id>0 ORDER BY id LIMIT 1",
            r => (Id: r.GetInt32(0), Parent: r.GetInt32(1))).Single();
        void Check(long round)
        {
            Assert.Null(published.Current(Activity, round));
            Assert.Equal(baseline.Round, published.Current(Activity)!.Round);
            var visible = query.Trace(new());
            Assert.Equal(Baseline, visible.Summary);
            Assert.NotEmpty(visible.Alerts);
            using var main = Main();
            Assert.Equal(1, main.Number("SELECT COUNT(*) FROM std_projection_applied WHERE scope_version_id=@p0 AND result_ref='Quarantined' AND visible=0", round));
        }
        try
        {
            src.Write("UPDATE PTask SET company_id=0 WHERE id=@p0", task.Id);
            var switched = await Publish(Activity);
            Check(switched);
            Assert.Empty(published.Restore(Activity, switched).Rows("CodeRelation"));
            src.Write("UPDATE PTask SET company_id=@p0 WHERE id=@p1", task.Company, task.Id);
            src.Write("UPDATE CodeRelation SET parent_id=-100 WHERE id=@p0", unit.Id);
            var orphan = await Publish(Activity);
            Check(orphan);
            var key = published.Restore(Activity, orphan).Inputs["CodeRelation"];
            Assert.Contains(query.Issues(Activity, key, 1, 10).Items, i => i.Reason == "Parent");
            log.WriteLine("T31 rounds {0}/{1} quarantined, indirect rows read after company change=0, old visible round={2}", switched, orphan, baseline.Round);
        }
        finally
        {
            src.Write("UPDATE PTask SET company_id=@p0 WHERE id=@p1", task.Company, task.Id);
            src.Write("UPDATE CodeRelation SET parent_id=@p0 WHERE id=@p1", unit.Parent, unit.Id);
            await Publish(Activity);
        }
        Assert.Empty(query.Trace(new()).Alerts);
    }

    [LabFact]
    public async Task T32_WinnerFlagRetainsEventExcludesItFromTotals()
    {
        using var src = Source(Activity);
        var id = src.Number("SELECT MIN(id) FROM Winner WHERE `delete`=0");
        Assert.True(id > 0);
        try
        {
            src.Write("UPDATE Winner SET `delete`=1 WHERE id=@p0", id);
            var round = await Publish(Activity);
            var trace = query.Trace(new(Round: round.ToString()));
            Assert.Equal(1, trace.Summary.Candidates);
            var retained = trace.Items.Single().Units.SelectMany(u => u.Winners).Single(w => w.Id == id.ToString());
            Assert.True(!retained.Eligible && retained.Deleted == "1");
            var raw = query.Raw(Activity, published.Restore(Activity, round).Inputs["Winner"], retained.Observation);
            Assert.Contains(raw, f => f.Name == "delete" && f.Value == "1");
            Assert.Contains(raw, f => f.Name == "code" && f.Value == null && f.State == "受保护");
            log.WriteLine("T32 round {0}: both winner rows retained, one candidate counted, raw code redacted", round);
        }
        finally
        {
            src.Write("UPDATE Winner SET `delete`=0 WHERE id=@p0", id);
            await Publish(Activity);
        }
        Assert.Equal(Baseline, query.Trace(new()).Summary);
    }
}
