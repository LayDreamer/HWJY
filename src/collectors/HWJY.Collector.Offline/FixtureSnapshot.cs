using System.Runtime.CompilerServices;
using System.Text.Json;
using HWJY.Collector.Core;

namespace HWJY.Collector.Offline;

public interface IFixtureReader
{
    Task<Image> Fetch(CancellationToken ct);
}
public sealed class SyntheticFile(Adapter adapter) : IFixtureReader
{
    public Task<Image> Fetch(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Wire.Load<Image>(adapter.Source,"sample"));
    }
}
public sealed record Cursor(string Binding,string Object,int Next,string PrefixDigest);
public sealed record Page(Batch Batch,Cursor Next);
public sealed class FixtureSnapshot : ISnapshot
{
    private readonly Dictionary<string,string[]> data = [];
    private readonly Dictionary<string,string> schemas = [];
    private readonly string binding;
    private readonly string fingerprint;
    private bool closed;
    public SourceProfile Profile { get; }
    public Review Review { get; }
    public int Attempts { get; }
    public int Observed { get; }
    public int Selected => data.Values.Sum(x=>x.Length);

    private FixtureSnapshot(Adapter adapter,Plan p, Image image, Window window,int attempts,CancellationToken ct)
    {
        Attempts=attempts;
        Observed=image.Count;
        var (rows,review)=adapter.Inspect(p,image,ct);
        Review=review;
        var objects=adapter.Shapes.Where(s=>p.Objects.Contains(s.Name)).Select((s,i)=>
        {
            schemas[s.Name]=s.Schema;
            data[s.Name]=rows.Where(x=>x.Object==s.Name && x.Changed<=window.Through &&
                (window.After==null || x.Changed>window.After.Value-window.Overlap))
                .Select(x=>JsonSerializer.Serialize(x)).ToArray();
            return new ObjectProfile(i+1,s.Name,"Id,Version","Scope","Changed",s.Names,
                Budget:new ReadBudget(MaxBatches:10000));
        }).ToArray();
        Profile=new(adapter.Source,p.Scope.Instance,p.Scope.Company,"SYNTHETIC",objects,1,p.Page,
            (p.TimeoutMs+999)/1000,p.Retries,window.After==null?"FullSnapshot":"CandidateWindow")
        { Boundary=Digests.Hash(JsonSerializer.Serialize(new {p,window,image.Snapshot,schemas})) };
        fingerprint=Profile.Fingerprint;
        binding=Digests.Hash(fingerprint+JsonSerializer.Serialize(image));
    }

    public static async Task<FixtureSnapshot> Open(Adapter adapter,Plan plan,IFixtureReader reader,
        Window window,CancellationToken ct)
    {
        adapter.Authorize(plan);
        plan=plan with {Objects=plan.Objects.ToArray()};
        if(window.After>=window.Through || window.Overlap<TimeSpan.Zero ||
            window.Overlap>TimeSpan.FromDays(31) || window.After?.UtcTicks<window.Overlap.Ticks)
            throw new InvalidDataException("SRC.Window");
        for(int attempt=1;;attempt++)
        {
            ct.ThrowIfCancellationRequested();
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(plan.TimeoutMs);
            try
            {
                var image=await reader.Fetch(timeout.Token).WaitAsync(timeout.Token);
                timeout.Token.ThrowIfCancellationRequested();
                var result=new FixtureSnapshot(adapter,plan,image,window,attempt,ct);
                ct.ThrowIfCancellationRequested();
                return result;
            }
            catch(OperationCanceledException) when(!ct.IsCancellationRequested && timeout.IsCancellationRequested)
            {
                if(attempt>plan.Retries) throw new TimeoutException("SRC.Timeout");
            }
            catch(TimeoutException) when(attempt<=plan.Retries) { }
            await Task.Delay(25*attempt,ct);
        }
    }
    // Reopen under the original plan and snapshot. The runner may retry after partial staging.
    public async Task<ISnapshot> Reopen(Adapter adapter,Plan plan,IFixtureReader reader,Window window,CancellationToken ct)
    {
        Guard(ct);
        var next=await Open(adapter,plan,reader,window,ct);
        if(next.binding==binding) return next;
        await next.DisposeAsync();
        throw new InvalidDataException("SRC.Drift");
    }
    public static Window Full => new(null,DateTimeOffset.MaxValue,TimeSpan.Zero);
    private void Guard(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(closed,this);
        if(Review.Blocked || Profile.Fingerprint!=fingerprint) throw new InvalidDataException("SRC.Quarantine");
    }
    public Task<(string Schema,int Count)> Inspect(ObjectProfile table,CancellationToken ct)
    {
        Guard(ct);
        if(!Profile.Objects.Any(o=>o.Id==table.Id && JsonSerializer.Serialize(o)==JsonSerializer.Serialize(table))) throw new InvalidDataException("SRC.Object");
        return Task.FromResult((schemas[table.Name],data[table.Name].Length));
    }
    // Prefix is a consistency check for a local restart, never an authorization token.
    public async IAsyncEnumerable<Page> Pages(ObjectProfile table,Cursor? resume,
        [EnumeratorCancellation] CancellationToken ct=default)
    {
        await Inspect(table,ct);
        var lines=data[table.Name];
        string prefix=binding;
        var start=resume?.Next??0;
        if(resume!=null && (resume.Binding!=binding || resume.Object!=table.Name || start<=0 ||
            start>lines.Length || (start!=lines.Length && start%Profile.Page!=0)))
            throw new InvalidDataException("SRC.Cursor");
        for(int offset=0;offset<lines.Length;offset+=Profile.Page)
        {
            ct.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(closed,this);
            int next=Math.Min(lines.Length,offset+Profile.Page);
            var batch=new Batch(lines[offset..next]);
            prefix=Digests.Hash(prefix+batch.Digest);
            if(next==start && resume!.PrefixDigest!=prefix) throw new InvalidDataException("SRC.Prefix");
            if(next>start) yield return new(batch,new(binding,table.Name,next,prefix));
        }
    }
    public async IAsyncEnumerable<Batch> Read(ObjectProfile table,[EnumeratorCancellation] CancellationToken ct)
    {
        await foreach(var page in Pages(table,null,ct)) yield return page.Batch;
    }
    public Task Verify(CancellationToken ct) { Guard(ct); return Task.CompletedTask; }
    public ValueTask DisposeAsync() { closed=true; return ValueTask.CompletedTask; }
}
public static class OfflineEntry
{
    public static async Task<int> Run(Adapter adapter,string[] args)
    {
        using var stop=new CancellationTokenSource();
        Console.CancelKeyPress+=(_,e)=>{ e.Cancel=true; stop.Cancel(); };
        try
        {
            if(args is not ["--synthetic"]) throw new InvalidDataException();
            var p=Wire.Load<Plan>(adapter.Source,"synthetic");
            await using var s=await FixtureSnapshot.Open(adapter,p,new SyntheticFile(adapter),
                FixtureSnapshot.Full,stop.Token);
            foreach(var g in s.Review.Issues.GroupBy(x=>x.Code)) Console.WriteLine($"{g.Key} count={g.Count()}");
            int pages=0,rows=0;
            foreach(var o in s.Profile.Objects)
            {
                var (_,count)=await s.Inspect(o,stop.Token);
                int seen=0;
                await foreach(var batch in s.Read(o,stop.Token)) { seen+=batch.Rows.Length; pages++; }
                if(seen!=count) throw new InvalidDataException();
                rows+=seen;
            }
            await s.Verify(stop.Token);
            Console.WriteLine($"SYNTHETIC {adapter.Source} observed={s.Observed} rows={rows} pages={pages} attempts={s.Attempts}");
            return 0;
        }
        catch(Exception ex)
        {
            Console.Error.WriteLine(ex switch {
                TimeoutException=>"SRC.Timeout", OperationCanceledException=>"SRC.Cancelled",
                JsonException=>"SRC.Format", IOException=>"SRC.File", _=>"SRC.Denied" });
            return 2;
        }
    }
}
