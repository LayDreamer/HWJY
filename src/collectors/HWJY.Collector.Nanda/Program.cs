using HWJY.Collector.Core;
using HWJY.Collector.Local;
using HWJY.Collector.Nanda;
using MySqlConnector;

if (args.Length is not (2 or 6 or 7)) { Console.Error.WriteLine("HWJY.Collector.Nanda <profile> <schedule>"); return 2; }
using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; shutdown.Cancel(); };
try
{
    ICollectionRuntime target = RuntimeFactory.Create();
    var p = target.Source(args[0]);
    if (args.Length >= 6 && target.Extended && p.Objects[0].Columns != null)
        p = p with { Page=int.Parse(args[2]), Timeout=int.Parse(args[3]), Retries=int.Parse(args[4]), ProfileVersion=int.Parse(args[5]) };
    Window? window=null;
    IReadRoster roster=target.Roster;
    if(p.Objects.All(o=>o.Columns!=null))
    {
        if(args.Length!=7 || args[6]!="authorized" || !Console.IsInputRedirected) throw new InvalidDataException("G1.Scope");
        var input=System.Text.Json.JsonSerializer.Deserialize<CaptureInput>(Console.In.ReadLine()!)??throw new InvalidDataException("G1.Scope");
        if(input.Keys.Physical!=target.Roster.PhysicalScope(p)) throw new InvalidDataException("G1.Scope");
        foreach(var o in p.Objects.Where(o=>o.Scope is "roster" or "mock_scope" || o.Name=="User"))
            if(input.Keys.Allowed(p,o).Except(target.Roster.Allowed(p,o)).Any()) throw new InvalidDataException("G1.Scope");
        p=input.Keys.Bind(target,p,input.Revision);
        roster=input.Keys;
        window=input.Range;
    }
    var replies=System.Threading.Channels.Channel.CreateBounded<string>(1);
    if (target.Extended && args.Length>=6 && Console.IsInputRedirected)
        _ = Task.Run(async () =>
        {
            while(await Console.In.ReadLineAsync() is {} line && line!="cancel")
                await replies.Writer.WriteAsync(line);
            await shutdown.CancelAsync();
        });
    async Task Permit(Grant grant,CancellationToken ct)
    {
        var ticket=$"{grant.Leader.Round}/{grant.Leader.Attempt}/{grant.Leader.Token}";
        Console.WriteLine("Permit "+ticket);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        if(await replies.Reader.ReadAsync(timeout.Token)!=ticket) throw new InvalidDataException("G1.Permit");
        target.Probe("permitted");
    }
    var store = new NandaStore(() => target.Agent(p),args.Length==7?Permit:null);
    var runner = new CollectionRunner(p, store, ct => NandaSnapshot.Open(target.Reader(p), p, ct, roster,window),
        ex => ex is MySqlException { IsTransient: true },target.Probe);
    await runner.Run(args[1], shutdown.Token);
    Console.WriteLine($"CollectorPeakBytes={System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64}");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex is MySqlException db ? $"MySQL {db.Number} {Safe(db)}" :
        ex.Message.StartsWith("G1.") ? ex.Message : ex.GetType().Name);
    return 1;
}
static string Safe(MySqlException e) => e.Message.StartsWith("G1.") ? e.Message : "G1.Database";
