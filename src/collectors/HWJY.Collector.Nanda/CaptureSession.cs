using HWJY.Collector.Core;
using MySqlConnector;

namespace HWJY.Collector.Nanda;

public static class CaptureSession
{
    public static SourceProfile Validate(ConfiguredRuntime target,ProbeRequest req)
    {
        var original=target.Source(req.Alias);
        var p=original with {Page=req.Page,Timeout=req.Timeout,Retries=req.Retries,ProfileVersion=req.Version};
        if(req.Version<original.ProfileVersion || req.Keys.Physical ||
           req.Keys.Bind(target,p,req.Revision).Fingerprint!=req.Fingerprint)
            throw new InvalidDataException("G1.Identity");
        foreach(var o in p.Objects.Where(o=>o.Scope is "roster" or "mock_scope" || o.Name=="User"))
            if(req.Keys.Allowed(p,o).Except(target.Allowed(p,o)).Any()) throw new InvalidDataException("G1.Scope");
        return req.Keys.Bind(target,p,req.Revision);
    }

    public static async Task<string> Inspect(ConfiguredRuntime target,ProbeContract channel,ProbeRequest req,CancellationToken ct)
    {
        var p=Validate(target,req);
        target.CheckAgent(p);
        await using var snap=(NandaSnapshot)await NandaSnapshot.Open(target.Reader(p),p,ct,req.Keys);
        foreach(var obj in p.Objects)
        {
            var check=await snap.Inspect(obj,ct);
            if(check.Count>obj.Limits.Rows) throw new InvalidDataException("G1.Budget");
        }
        await snap.Verify(ct);
        return channel.Reply(req,"",snap.Checks.ToArray());
    }

    public static async Task Run(ICollectionRuntime target,string[] args,TextReader inputStream,TextWriter output,
        bool redirected,CancellationTokenSource shutdown)
    {
        var p = target.Source(args[0]);
        if (args.Length >= 6 && target.Extended && p.Objects[0].Columns != null)
            p = p with { Page=int.Parse(args[2]), Timeout=int.Parse(args[3]), Retries=int.Parse(args[4]), ProfileVersion=int.Parse(args[5]) };
        if(!target.Local && (p.Page is <1 or >500 || p.Timeout is <1 or >30 || p.Retries is <0 or >4 ||
            p.ProfileVersion<target.Source(p.Alias).ProfileVersion)) throw new InvalidDataException("G1.Profile");
        Window? window=null;
        ProbeRequest? request=null;
        NandaSnapshot? snapshot=null;
        IReadRoster roster=target.Roster;
        if(p.Objects.All(o=>o.Columns!=null))
        {
            if(args.Length!=7 || args[6]!="authorized" || !redirected) throw new InvalidDataException("G1.Scope");
            var input=System.Text.Json.JsonSerializer.Deserialize<CaptureInput>((await inputStream.ReadLineAsync(shutdown.Token))!)??throw new InvalidDataException("G1.Scope");
            if(input.Keys.Physical!=target.Roster.PhysicalScope(p)) throw new InvalidDataException("G1.Scope");
            foreach(var o in p.Objects.Where(o=>o.Scope is "roster" or "mock_scope" || o.Name=="User"))
                if(input.Keys.Allowed(p,o).Except(target.Roster.Allowed(p,o)).Any()) throw new InvalidDataException("G1.Scope");
            p=input.Keys.Bind(target,p,input.Revision);
            roster=input.Keys;
            window=input.Range;
            if(target is ConfiguredRuntime configured)
            {
                request=ProbeContract.Channel().Receive(input.Challenge??throw new InvalidDataException("G1.Channel"));
                if(request.TaskKey!=args[1] || Validate(configured,request).Fingerprint!=p.Fingerprint ||
                   request.RangeDigest!=Digests.Hash(System.Text.Json.JsonSerializer.Serialize(window)))
                    throw new InvalidDataException("G1.Task");
            }
        }
        var replies=System.Threading.Channels.Channel.CreateBounded<string>(1);
        if (target.Extended && args.Length>=6 && redirected)
            _ = Task.Run(async () =>
            {
                try
                {
                    while(await inputStream.ReadLineAsync(shutdown.Token) is {} line && line!="cancel")
                        await replies.Writer.WriteAsync(line,shutdown.Token);
                    await shutdown.CancelAsync();
                }
                catch(IOException) { if(!shutdown.IsCancellationRequested) shutdown.Cancel(); }
                catch(OperationCanceledException) when(shutdown.IsCancellationRequested) { }
                catch(ObjectDisposedException) when(shutdown.IsCancellationRequested) { }
            });
        async Task Permit(Grant grant,CancellationToken ct)
        {
            var ticket=$"{grant.Leader.Round}/{grant.Leader.Attempt}/{grant.Leader.Token}";
            var proof=request==null?"":" "+ProbeContract.Channel().Reply(request,ticket,snapshot!.Checks.ToArray());
            await output.WriteLineAsync("Permit "+ticket+proof);
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            if(await replies.Reader.ReadAsync(timeout.Token)!=ticket) throw new InvalidDataException("G1.Permit");
            target.Probe("permitted");
        }
        var store = new NandaStore(() => target.Agent(p),args.Length==7?Permit:null);
        var runner = new CollectionRunner(p, store, async ct => snapshot=(NandaSnapshot)await NandaSnapshot.Open(target.Reader(p), p, ct, roster,window),
            ex => ex is MySqlException { IsTransient: true },target.Probe);
        await runner.Run(args[1], shutdown.Token);
    }
}
