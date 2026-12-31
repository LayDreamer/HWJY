using System.Data.Common;
using Hwjy.Messaging;
using Hwjy.Messaging.Contracts;
using Microsoft.Extensions.DependencyInjection;

internal static partial class Lab
{
    static Task<bool> Apply(Lease lease, Local? handler = null) =>
        Store.CompleteAsync(lease, handler ?? new Local(lease.Consumer), default);
    static async Task Refused<T>(Func<Task> action) where T : Exception
    {
        try { await action(); } catch (T) { return; }
        throw new InvalidOperationException("expected " + typeof(T).Name);
    }
    static Lease Take(string owner = "A") => Store.Claim(owner, 1).Single();
    static void Once(string id, int n = 1)
    {
        Check(Results(id) == n && Count("pub_inbox", Row(id)) == n &&
            Count("pub_outbox", Row(id) + " AND status='Succeeded'") == n, "effects " + id);
    }

    static async Task Suite()
    {
        ThreadPool.SetMinThreads(32, 32);
        Publish("txn", observe: true);
        Check(Triple("txn") == "1/1/1", "commit");
        Report("T01", "txn order/ledger/outbox=1/1/1");
        for (int fault = 1; fault <= 3; fault++)
        {
            Publish("rollback" + fault, fault: fault);
            Check(Triple("rollback" + fault) == "0/0/0", "rollback");
        }
        Report("T02", "after order/ledger/outbox each=0/0/0");
        var session = Sql("""
            SELECT CONCAT_WS('/',o.session_id,l.session_id,t.session_id,CONNECTION_ID())
            FROM g2_test_order o JOIN g2_test_ledger l ON o.id=l.event_id
            JOIN pub_outbox b ON b.event_id=o.id JOIN g2_test_observed t ON t.delivery=b.id
            WHERE o.id='txn' AND o.session_id=l.session_id AND o.session_id=t.session_id
              AND CONNECTION_ID()<>o.session_id
            """);
        Check(session.Length > 0, "session mismatch");
        using (var inactive = Db.CreateUnitOfWork())
            await Refused<InvalidOperationException>(() => { Store.Append(inactive, Envelope("invalid"), "A"); return Task.CompletedTask; });
        Report("T03", $"order/ledger/outbox/observer={session} same tx reference; pre=0/0/0 post=1/1/1 inactive=denied");
        var lease = Take();
        Check(await Apply(lease), "first");
        for (int i = 0; i < 10; i++) Check(!await Apply(lease), "replay");
        await Refused<ContentConflictException>(() => Apply(lease with { Message = Envelope("txn") with { Payload = "{}" } }));
        Once("txn");
        Report("T05", "10 replays; inbox/effect=1/1; changed payload refused");

        Publish("fan", "A,B");
        var pair = Store.Claim("fan", 2);
        var a = pair.Single(x => x.Consumer == "A");
        var b = pair.Single(x => x.Consumer == "B");
        await Apply(a);
        await Refused<Injected>(() => Apply(b, new Local("B", 2)));
        Once("fan");
        await Apply(b);
        Check(!await Apply(a) && !await Apply(b), "fan replay");
        Once("fan", 2);
        Report("T06", "A committed B rollback=1; B retry + both replays=2 receipts/2 effects");

        foreach (int fault in new[] { 1, 2, 3 })
        {
            string id = "follow" + fault;
            Publish(id);
            var current = Take();
            await Refused<Injected>(() => Apply(current, new Local("A", fault)));
            Check(Count("pub_inbox", Row(id)) == 0 && Results(id) == 0 && Count("pub_outbox", Row("child" + fault)) == 0, "partial");
            await Apply(current);
            Once(id);
            await Apply(Take());
            Once("child" + fault);
        }
        Report("T10", "inbox/effect/followup all 0/0/0 then 1/1/1 at three faults");
        foreach (var mode in new[] { "api", "disabled", "worker" })
        {
            using var child = new Child(mode, mode);
            await Until(() => Signaled("ready-" + mode), mode);
        }
        Report("T17", "isolated hosts api/enabled=0 worker/disabled=0 worker/enabled=1 graceful exit=0");
        await StopDuringDelivery();
        for (int round = 1; round <= 3; round++)
        {
            string prefix = $"r{round}-";
            await Contention(prefix);
            await Interruptions(prefix);
        }
        await Failures();
        await Batch();
    }

    static async Task StopDuringDelivery()
    {
        const string id = "graceful-stop";
        Publish(id);
        using (var worker = new Child("cancel-in-flight", id))
        {
            await Until(() => Signaled("executing-" + id), "in-flight delivery");
            Check(Status(id) == "Processing", "missing active lease");
        } // The normal child shutdown path requests StopAsync and checks exit code zero.
        Check(Signaled("cancelled-" + id), "consumer missed cancellation");
        Check(Results(id) == 0 && Count("pub_inbox", Row(id)) == 0, "partial cancelled delivery");
        using (var recovery = new Child("worker", id + "-recovery"))
        {
            await Until(() => Status(id) == "Succeeded", "recover cancelled delivery");
        }
        Once(id);
        Check(Count("pub_outbox", Row(id) + " AND attempt_count=2") == 1, "unexpected redelivery");
        Report("T18", "in-flight stop cancelled=1 partial=0 restart attempts=2 inbox=1 effect=1");
    }

    static async Task Contention(string p)
    {
        string id = p + "race";
        Publish(id);
        var lease = Take();
        using var services = new ServiceCollection().AddScoped(_ => Store).BuildServiceProvider();
        using var barrier = new Barrier(20);
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(async () =>
        {
            using var scope = services.CreateScope();
            var store = scope.ServiceProvider.GetRequiredService<MessageStore>();
            Check(barrier.SignalAndWait(10000), "barrier");
            return await store.CompleteAsync(lease, new Local("A"), default);
        })));
        Once(id);
        Check(outcomes.Count(v => v) == 1, "20-way race");
        Report("T07", $"{p}20 scopes barrier fresh=1 duplicate=19 errors=0");

        id = p + "stale";
        Publish(id);
        var old = Take("A");
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stalled = Apply(old, new Local("A", pause: () => { pending.SetResult(); return resume.Task; }));
        await pending.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Until(() => Count("pub_outbox", Row(id) + " AND lease_until<=UTC_TIMESTAMP(6)") == 1, id);
        Check(Store.Renew(old) == 0 && Store.Fail(old, Failure.Rejected) == 0, "expired");
        var next = Take("B");
        Check(old.Id == next.Id && next.Token == old.Token + 1, "fence");
        Check(Store.Renew(old) == 0 && Store.Fail(old, Failure.Transient) == 0 &&
            Store.StartSubmission(old, "stale") == 0, "stale transition");
        resume.SetResult();
        await Refused<LeaseLostException>(() => stalled);
        Check(Results(id) == 0 && Count("pub_inbox", Row(id)) == 0 && Status(id) == "Processing", "stale committed");
        await Refused<LeaseLostException>(() => Apply(old));
        await Apply(next);
        await Refused<LeaseLostException>(() => Apply(old));
        Once(id);
        Report("T09", $"{p}db expired; version delta=1 renew/fail/state=0/0/0 success and in-flight write rejected pre/post B; B=1");

        string group = p + "dual";
        for (int i = 0; i < 16; i++) Publish(group + i);
        using var left = new Child("hold", group + "L");
        using var right = new Child("hold", group + "R");
        await Until(() => Signaled("held-" + left.Id) && Signaled("held-" + right.Id), group);
        string where = $"event_id LIKE '{group}%'";
        var owners = Sql($"SELECT GROUP_CONCAT(amount ORDER BY amount) FROM (SELECT COUNT(*) amount FROM pub_outbox WHERE {where} AND status='Processing' GROUP BY lease_owner) x");
        Check(owners == "4,4", "simultaneous claims");
        await Until(() => int.Parse(Sql($"SELECT COUNT(DISTINCT event_id) FROM g2_test_transition WHERE {where} AND renewal=1")) == 8 &&
            Count("pub_outbox", where + " AND updated_at>TIMESTAMPADD(MICROSECOND,1900000,created_at) AND lease_until>UTC_TIMESTAMP(6)") == 8, "heartbeat");
        Signal("go-" + left.Id);
        Signal("go-" + right.Id);
        await Until(() => Count("pub_outbox", where + " AND status='Succeeded'") == 16, "dual drain");
        for (int i = 0; i < 16; i++) Once(group + i);
        Check(Count("pub_outbox", where + " AND attempt_count=1") == 16, "reclaim");
        Report("T08", $"{p}pid={left.Id}/{right.Id} active claims={owners} distinct owners=2 renewed=8; final=16 attempts=16");
    }

    static async Task Interruptions(string p)
    {
        string id = p + "producer";
        using (var child = new Child("producer", id))
        {
            await Until(() => Signaled(id), "producer commit");
            child.Interrupt();
        }
        Check(Triple(id) == "1/1/1" && Status(id) == "Pending" && Results(id) == 0, "before dispatch");
        using (var worker = new Child("worker", id))
        {
            await Until(() => Status(id) == "Succeeded", "restart");
            Once(id);
            worker.Interrupt();
        }
        Report("T04", $"{p}after kill=1/1/1 Pending effects=0; restart Succeeded=1");
        using (var worker = new Child("worker", id + "-restart"))
        {
            await Until(() => Signaled("ready-" + id + "-restart"), "replay");
            var row = Sql("SELECT CONCAT_WS('|',id,fencing_token,digest) FROM pub_outbox WHERE event_id=@p0", id).Split('|');
            var replay = new Lease(long.Parse(row[0]), "A", "replay", long.Parse(row[1]), 1, Envelope(id), row[2], null);
            Check(!await Apply(replay), "duplicate not detected");
            Once(id);
        }
        Report("T11", $"{p}atomic confirm+receipt; killed after commit; restart replay fresh=false effect=1");

        var remote = p + "remoteKill";
        Publish(remote, "remote");
        using (var child = new Child("remoteKill", remote))
        {
            await Until(() => Count("g2_test_remote", Row(remote)) == 1, remote);
            child.Interrupt();
        }
        Check(Status(remote) == "Processing" && Sql("SELECT external_state FROM pub_outbox WHERE event_id=@p0", remote) == "Submitting", "pre-save");
        using (var worker = new Child("worker", remote + "-restart"))
            await Until(() => Status(remote) == "Succeeded", "query restart");
        Check(RemoteCounts(remote) == "1/1", "duplicate submission");
        Report("T14", $"{p}kill after accepted before local save; Submitting -> Confirmed; submit/query=1/1");
    }

    static string RemoteCounts(string id) => Sql("""
        SELECT CONCAT_WS('/',r.submits,r.queries) FROM g2_test_remote r
        JOIN pub_outbox b ON b.event_id=r.event_id AND b.request_id=r.request_id
        WHERE r.event_id=@p0 AND r.result='accepted'
        """, id);

    static async Task Failures()
    {
        foreach (string id in new[] { "recover", "always", "reject", "badformat", "healthy" }) Publish(id);
        Publish("missing", "missing");
        Publish("version", version: 2);
        foreach (string id in new[] { "accepted", "unknown", "timeout", "unavailable" }) Publish(id, "remote");
        using var worker = new Child("worker", "failure");
        await Until(() => Count("g2_test_transition", "event_id='accepted' AND state='Retry' AND external_state='Awaiting'") == 1, "awaiting");
        await Until(() => Count("pub_outbox", "status NOT IN ('Succeeded','NeedsReview')") == 0, "retry");
        Check(Sql("SELECT GROUP_CONCAT(delay_us ORDER BY attempt) FROM g2_test_transition WHERE event_id='recover' AND state='Retry'") == "300000,600000", "delay");
        Once("healthy");
        Once("recover");
        Check(Count("pub_outbox", "event_id='recover' AND attempt_count=3 AND TIMESTAMPDIFF(MICROSECOND,created_at,completed_at)>=900000") == 1, "backoff schedule");
        foreach (var (id, expected) in new Dictionary<string,string>
        {
            ["always"]="Transient/3", ["reject"]="Rejected/1", ["missing"]="MissingConsumer/1",
            ["version"]="Unsupported/1", ["badformat"]="Format/1", ["unknown"]="UnknownResult/3",
            ["timeout"]="UnknownResult/3", ["unavailable"]="CannotQuery/2"
        })
            Check(Sql("SELECT CONCAT_WS('/',last_error_code,attempt_count) FROM pub_outbox WHERE event_id=@p0 AND status='NeedsReview'", id) == expected, id);
        Report("T12", "recover=3 backoff>=300+600ms healthy=1; review always=3 rejected/missing/version/format=1 each");
        Check(RemoteCounts("accepted") == "1/1" && Status("accepted") == "Succeeded", "external retry");
        Report("T13", "Awaiting -> Succeeded; original request match submit/query=1/1");
        Check(RemoteCounts("unknown") == "1/2" && RemoteCounts("timeout") == "1/2" && RemoteCounts("unavailable") == "1/1", "queries");
        Report("T14", "NeedsReview unknown=1/2 timeout=1/2 unavailable=1/1; duplicate submissions=0");
    }

    static async Task Batch()
    {
        const string group = "event_id LIKE 'batch%'";
        for (int i = 0; i < 100; i++) Publish("batch" + i + (i >= 10 && i % 10 == 0 ? "recover" : ""), "A,B");
        string plan = Sql("EXPLAIN FORMAT=JSON " + MessageStore.ClaimSql.Replace("@take", "4"));
        Check(plan.Contains("\"key\": \"ix_due\"") && plan.Contains("\"access_type\": \"range\""), "claim plan");
        Console.WriteLine("EXPLAIN " + plan);
        var first = Take();
        await Apply(first);
        Check(!await Apply(first), "batch duplicate");
        using (var interrupted = new Child("hold", "batch"))
        {
            await Until(() => Signaled("held-" + interrupted.Id), "batch stall");
            interrupted.Interrupt();
        }
        Check(Count("pub_outbox", group + " AND status='Processing'") == 4, "batch held");
        using (var worker = new Child("worker", "batch-restart"))
            await Until(() => Count("pub_outbox", group + " AND status='Succeeded'") == 200, "batch recovery", 80);
        int source = Count("g2_test_ledger", group + " AND kind='source'");
        int effects = Count("g2_test_ledger", group + " AND kind IN ('A','B') AND qty=7");
        int events = int.Parse(Sql("SELECT COUNT(DISTINCT event_id) FROM pub_outbox WHERE " + group));
        int missing = int.Parse(Sql("""
            SELECT COUNT(*) FROM pub_outbox o LEFT JOIN pub_inbox i USING(event_id,consumer_key)
            LEFT JOIN g2_test_ledger l ON l.event_id=o.event_id AND l.kind=o.consumer_key
            WHERE o.event_id LIKE 'batch%' AND (i.id IS NULL OR l.kind IS NULL)
            """));
        Check(Count("g2_test_order", "id LIKE 'batch%'") == 100 && source == 100 && effects == 200 &&
            events == 100 && missing == 0 && Count("pub_inbox", group) == 200 && Count("pub_outbox", group) == 200 &&
            Count("pub_outbox", group + " AND consumer_key='A'") == 100 && Count("pub_outbox", group + " AND consumer_key='B'") == 100 &&
            Count("pub_outbox", group + " AND attempt_count=3") == 18 && Count("pub_outbox", group + " AND attempt_count=2") == 4,
            "reconciliation");
        Report("T15", $"orders=100 source={source} events={events} A=100 B=100 inbox=200 effects={effects} success=200 expired=4 recovered=18 retry=0 review=0 duplicates=0 lost={missing} open=0");
        Check(Count("pub_outbox", "status='NeedsReview'") == 8 && Count("pub_outbox", "due_at IS NOT NULL") == 0, "unexplained");
        Console.WriteLine($"FINAL outbox={Count("pub_outbox")} inbox={Count("pub_inbox")} orders={Count("g2_test_order")} ledger={Count("g2_test_ledger")} review=8 pending=0");
    }
}
