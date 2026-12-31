using MySqlConnector;
using Nanda.Segments;
using System.Diagnostics;
using System.Text.Json;

internal static partial class Lab
{
    static void Check(bool ok, string message) { if (!ok) throw new InvalidDataException("Test." + message); }
    static void Pass(string check) => Console.WriteLine("PASS " + check);
    static void Reject(Action action, string reason)
    {
        try { action(); }
        catch (Exception ex) when (ex.Message == reason || ex.GetType().Name == reason) { Pass("reject " + reason); return; }
        throw new InvalidDataException("Test.Accepted." + reason);
    }
    static Runner Agent(Action<string, Journal>? hook = null, Action<Progress>? progress = null) =>
        new(() => Open(true), () => Open(false)) { Probe = hook, Report = progress };
    static async Task<int> Main(string[] args)
    {
        try
        {
            if (args is ["handover", var file])
            {
                using var stream = File.OpenRead(file);
                var input = JsonSerializer.Deserialize<Rehearsal>(stream)!;
                var result = Handover.Evaluate(input);
                Console.WriteLine(JsonSerializer.Serialize(result));
                return result.StopReceipt == null ? 3 : 0;
            }
            if (args is ["crash"])
            {
                using var db = Open(true);
                Agent((step, _) => { if (step == "page") Environment.Exit(37); }).Run(20, Short(Profile(db)), default);
                return 1;
            }
            if (args is not (["recovery"] or ["capacity"])) return 2;
            Install();
            using var src = Open(true, true);
            using var ods = Open(false, true);
            var p = Profile(src, args[0] == "capacity");
            // Refuse a substituted source even if an incorrect initial authority was issued.
            if (args[0] == "recovery")
            {
                var wrong = p with { Instance = Guid.NewGuid().ToString() };
                Authorize(ods, wrong);
                Reject(() => Agent().Run(99, wrong, default), "Instance");
            }
            Authorize(ods, p);
            using var stop = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
            if (args[0] == "capacity")
            {
                Seed(src);
                Expand(src);
                Capacity(ods, p, stop.Token);
            }
            else
            {
                Check(Agent().Run(1, p, default).Rows == 0, "Empty");
                Pass("40 empty tables");
                Seed(src);
                Check(Agent().Run(2, p, default).Rows == 40, "Single");
                await Parity(p, ods);
                Recovery(src, ods, p);
            }
            Pass(args[0]);
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e is MySqlException m ? $"MySQL.{m.Number}" : e is InvalidDataException ? e.Message : e.GetType().Name);
            Console.Error.WriteLine(e.StackTrace);
            return 1;
        }
    }
    static Plan Short(Plan p) => p with { Limits = p.Limits with { Lease = 2 } };
    static void Capacity(MySqlConnection ods, Plan p, CancellationToken ct)
    {
        Progress? last = null;
        int maxReused = 0;
        var w = Stopwatch.StartNew();
        var agent = Agent(progress: x =>
        {
            if (x.Rows / 50000 != (last?.Rows ?? 0) / 50000) Console.WriteLine(JsonSerializer.Serialize(x));
            last = x;
            maxReused = Math.Max(maxReused, x.Reused);
        });
        using var cancel = new CancellationTokenSource();
        int prefix = 0;
        var partial = Agent(progress: x =>
        {
            if (x.Rows > 10500) { prefix = x.Rows; cancel.Cancel(); }
        });
        Reject(() => partial.Run(100, p, cancel.Token), "OperationCanceledException");
        Check(S(ods, "SELECT count(*) FROM ods_visible") == "0" &&
            S(ods, "SELECT count(*) FROM ods_item") == prefix.ToString(), "Invisible");
        Console.WriteLine($"INTERRUPT prefix={prefix} ms={w.ElapsedMilliseconds} visible=0");
        w.Restart();
        var result = agent.Run(100, p, ct);
        w.Stop();
        Console.WriteLine(JsonSerializer.Serialize(result));
        Check(result.Rows == Large.Values.Sum() + 34 && last!.Rows == result.Rows, "Total");
        var replay = agent.Run(100, p, ct);
        Check(replay.Reconciled && replay.Digest == result.Digest, "Replay");
        Check(S(ods, "SELECT COUNT(*) FROM ods_visible") == result.Rows.ToString(), "Published");
        using var cmd = new MySqlCommand("""
            SELECT a.obj,a.n,a.parts,a.pages,a.bytes,b.n,b.u FROM
             (SELECT o.obj,sum(o.n) n,count(*) parts,sum(o.pages) pages,sum(s.bytes) bytes
              FROM ods_part o JOIN (SELECT part,sum(bytes) bytes FROM ods_page WHERE run_id=100 GROUP BY part) s
              ON s.part=o.part WHERE o.run_id=100 GROUP BY o.obj) a
             JOIN (SELECT obj,count(*) n,count(DISTINCT pk) u FROM ods_visible GROUP BY obj) b ON a.obj=b.obj
            """, ods);
        int tables = 0;
        using (var r = cmd.ExecuteReader())
            while (r.Read())
            {
                string name = r.GetString(0);
                int n = Large.GetValueOrDefault(name, 1);
                Check(r.GetInt32(1) == n && r.GetInt32(5) == n && r.GetInt32(6) == n && r.GetInt32(2) == (n + 9999) / 10000, "Rows." + name);
                Console.WriteLine($"TABLE,{name},{n},{r[1]},{r[5]},{r[6]},{r[2]},{r[3]},{r[4]}");
                tables++;
            }
        Check(tables == 40 && maxReused > 20, "Tables");
        Console.WriteLine($"METRIC reusedPages={maxReused} ms={w.ElapsedMilliseconds} peakWorkingSet={Process.GetCurrentProcess().PeakWorkingSet64} replayAdded=0");
        Pass("40 tables unique/read/staged/visible");
    }
    static void Recovery(MySqlConnection src, MySqlConnection ods, Plan p)
    {
        string Head() => S(ods, "SELECT published FROM ods_control");
        Check(S(ods, "SELECT COUNT(*) FROM ods_visible WHERE pk<>1") == "0", "Foreign");
        Pass("foreign company, task, unlisted user and payment excluded");
        var runner = Agent();
        Reject(() => runner.Run(3, p with { Company = 2 }, default), "Scope");
        Reject(() => runner.Run(3, p with { Revision = 2 }, default), "Authority");
        Reject(() => runner.Run(3, p with { ConfigVersion = 2 }, default), "Authority");
        var canceled = new CancellationTokenSource();
        var paused = Agent((step, _) => { if (step == "page") canceled.Cancel(); });
        Reject(() => paused.Run(3, p, canceled.Token), "OperationCanceledException");
        Check(Head() == "2", "Cancel");
        var resumed = Agent();
        Check(resumed.Run(3, p, default).Rows == 40 && S(ods, "SELECT count(*) FROM ods_changes WHERE run_id=3") == "0", "Resume");
        Pass("cancel / resume / identical second snapshot");
        Action<string, Journal> block = (step, _) => { if (step == "permit") Exec(ods, "UPDATE ods_control SET permit=0"); };
        Reject(() => Agent(block).Run(4, p, default), "Authority");
        Check(Head() == "3", "Permit");
        Exec(ods, "UPDATE ods_control SET permit=1");
        int reused = 0;
        var lost = Agent((step, _) => { if (step == "ack") throw new IOException(); }, x => reused = x.Reused);
        Reject(() => lost.Run(4, p, default), "IOException");
        Check(Head() == "4" && runner.Run(4, p, default).Reconciled && reused == 40, "Ack");
        Pass("permit failure / reuse 40 pages / response lost / reconcile");
        Exec(src, """
            INSERT INTO SheetDetail(id,company_id,code,io_time) VALUES(10000,1,'A','2026-01-01'),(10001,1,'B','2026-01-01');
            """);
        bool once = false;
        var concurrent = Agent((step, _) =>
        {
            if (step != "page" || once || S(ods, "SELECT count(*) FROM ods_item WHERE run_id=5 AND obj='SheetDetail'") != "2") return;
            once = true;
            Exec(src, """
                UPDATE SheetDetail SET code='modified' WHERE id=1;
                UPDATE SheetDetail SET code='again' WHERE id=1;
                INSERT INTO SheetDetail(id,company_id,code,io_time) VALUES(10002,1,'C','2026-01-01');
                UPDATE StockDetail SET incount=9 WHERE id=1;
                UPDATE Winner SET `delete`=1 WHERE id=1;
                DELETE FROM SheetDetail WHERE id=10000;
                """);
        });
        Check(concurrent.Run(5, p, default).Rows == 42 && once, "ReadView");
        Check(runner.Run(6, p, default).Rows == 42, "Delta");
        foreach (var k in new[] { "Changed:3", "New:1", "MissingReview:1" })
            Check(S(ods, $"SELECT COUNT(*) FROM ods_changes WHERE run_id=6 AND kind='{k.Split(':')[0]}'") == k.Split(':')[1], "Change." + k);
        Pass("RR insert boundary, same-time rewrite, no-time change, flag, missing review 3/1/1");
        Reject(() => Agent((s, _) => { if (s == "page") throw new IOException(); }).Run(7, p, default), "IOException");
        Exec(src, "UPDATE Company SET sname='drift' WHERE id=1");
        Reject(() => runner.Run(7, p, default), "SnapshotDrift");
        Check(Head() == "6", "Drift");
        Pass("partial invisible / prefix drift");
        var corrupt = Agent((s, _) => { if (s == "permit") Exec(ods, "DELETE FROM ods_item WHERE run_id=8 AND obj='Stock'"); });
        Reject(() => corrupt.Run(8, p, default), "Incomplete");
        Check(Head() == "6", "Gap");
        var shortPlan = Short(p);
        Authorize(ods, shortPlan);
        using var db = Open(false);
        var first = new Journal(db, shortPlan, 10);
        first.Claim(shortPlan.Parts().Count());
        Reject(() => runner.Run(10, shortPlan, default), "Fence");
        Thread.Sleep(2200);
        var second = new Journal(db, shortPlan, 10);
        second.Claim(shortPlan.Parts().Count());
        Reject(() => first.Complete(shortPlan.Parts().First(), 0, 0, "old"), "Fence");
        second.Fail("ControlledStop");
        Check(runner.Run(10, shortPlan, default).Rows == 42, "Natural");
        Pass("natural expiry, takeover, old epoch refused, normal stop restart");
        using var child = Process.Start(new ProcessStartInfo("dotnet")
        {
            ArgumentList = { typeof(Lab).Assembly.Location, "crash" },
            UseShellExecute = false,
            CreateNoWindow = true
        })!;
        child.WaitForExit();
        Check(child.ExitCode == 37 && Head() == "10", "Child");
        Thread.Sleep(2250);
        Check(runner.Run(20, shortPlan, default).Rows == 42, "Crash");
        Pass("abnormal child exit 37 / process takeover");
        Authorize(ods, p);
        var down = new Runner(() => throw new IOException(), () => Open(false));
        Reject(() => down.Run(21, p, default), "IOException");
        Check(runner.Run(21, p, default).Rows == 42, "SourceRetry");
        Reject(() => new Runner(() => Open(true), () => throw new IOException()).Run(22, p, default), "IOException");
        Check(runner.Run(22, p, default).Rows == 42, "TargetRetry");
        Pass("source + ODS factory failures and retry");
        // Revoke the revision after a committed page, then recover under the original approval.
        var revoked = Agent((s, _) => { if (s == "page") Exec(ods, "UPDATE ods_control SET valid_until=utc_timestamp(6)"); });
        Reject(() => revoked.Run(24, p, default), "Authority");
        Check(Head() == "22", "Revoked");
        Exec(ods, "UPDATE ods_control SET valid_until=timestampadd(hour,1,utc_timestamp(6))");
        Check(runner.Run(24, p, default).Rows == 42, "Reauthorized");
        var tamper = Agent((s, _) => { if (s == "permit") Exec(ods, "UPDATE ods_item SET body=replace(body,'drift','other') WHERE run_id=25 AND obj='Company'"); });
        Reject(() => tamper.Run(25, p, default), "Integrity");
        var duplicate = Agent((s, _) => { if (s == "permit") Exec(ods, "INSERT INTO ods_item(run_id,obj,pk,part,seq,body) SELECT run_id,obj,pk,part+1,seq,body FROM ods_item WHERE run_id=26 LIMIT 1"); });
        try { duplicate.Run(26, p, default); throw new InvalidDataException("Test.Duplicate"); }
        catch (MySqlException e) when (e.Number == 1062) { Pass("cross-part duplicate refused"); }
        Check(Head() == "24", "Atomic");
        var changed = p with { Instance = Guid.NewGuid().ToString() };
        Authorize(ods, changed);
        Reject(() => runner.Run(27, changed, default), "Boundary");
        Authorize(ods, p);
        // Only disposable lab accounts are locked. Restore them even on assertion failure.
        foreach (bool isSource in new[] { true, false })
        {
            var admin = isSource ? src : ods;
            var account = isSource ? "'nd_read'@'%'" : "'nd_stage'@'%'";
            int id = isSource ? 28 : 29;
            Exec(admin, $"ALTER USER {account} ACCOUNT LOCK");
            try
            {
                try { runner.Run(id, p, default); throw new InvalidDataException("Test.Account"); }
                catch (MySqlException e) when (e.Number is 3118 or 1045) { Pass($"temporary login refusal source={isSource} code={e.Number}"); }
            }
            finally { Exec(admin, $"ALTER USER {account} ACCOUNT UNLOCK"); }
            Check(runner.Run(id, p, default).Rows == 42, "Unlock");
        }
        Check(S(ods, "SELECT retries FROM ods_status WHERE run_id=28") == "1", "Monitoring");
        Pass("revoke / tamper / boundary / database login restoration / status");
        ArchiveChecks(src, ods, p);
        Exec(ods, "UPDATE ods_control SET stopped=1");
        Reject(() => runner.Run(23, p, default), "Authority");
        Check(Head() == "31", "Stop");
        Pass("stop collection");
    }
}
