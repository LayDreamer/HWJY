using HWJY.Collector.Core;
using HWJY.Collector.Offline;
namespace HWJY.Collector.Offline.Tests;

sealed class MockApi(Image image,int timeouts=0,bool hang=false) : IFixtureReader
{
    public int Calls {get;private set;}
    public async Task<Image> Fetch(CancellationToken ct)
    {
        Calls++;
        if(hang) await Task.Delay(Timeout.Infinite,ct);
        if(Calls<=timeouts) throw new TimeoutException("masked");
        return image;
    }
}

// Test double only. The real G1 runner performs all sequencing, budget and retry decisions.
sealed class MemoryStore(SourceProfile profile,Dictionary<string,string> schemas,bool loseAck) : IAgentStore
{
    private readonly Dictionary<long,List<Batch>> staged=[];
    public int Claims,Failures,Publications;
    public int Total => staged.Values.SelectMany(x=>x).Sum(x=>x.Rows.Length);
    public Task<Grant> Claim(string schedule,CancellationToken ct)
    {
        Claims++;
        if(Publications==0) staged.Clear();
        var runs=profile.Objects.Select(o=>new Claim(o.Id,1,Claims,Claims,Publications>0?"Published":"Running",
            o.Name,schemas[o.Name],profile.ProfileVersion,profile.Company.ToString(),profile.Instance,profile.Database,
            staged.GetValueOrDefault(o.Id)?.Sum(b=>b.Rows.Length),profile.Fingerprint)).ToList();
        return Task.FromResult(new Grant("hwjy_src01_mock","image",runs));
    }
    public Task Renew(Grant grant,CancellationToken ct)=>Task.CompletedTask;
    public Task<long> Stage(Grant grant,long id,int sequence,Batch batch,CancellationToken ct)
    {
        if(!staged.TryGetValue(id,out var list)) staged.Add(id,list=[]);
        if(sequence!=list.Count+1 || Publications>0) throw new InvalidDataException();
        list.Add(batch);
        if(!loseAck && Claims==1) throw new TimeoutException();
        return Task.FromResult(id);
    }
    public Task Publish(Grant grant,List<Manifest> manifest,CancellationToken ct)
    {
        if(manifest.Count!=profile.Objects.Length) throw new InvalidDataException();
        foreach(var m in manifest)
        {
            List<Batch> list=staged.GetValueOrDefault(m.Id)??[];
            if(m.Rows!=list.Sum(b=>b.Rows.Length) || m.Batches!=list.Count ||
                m.Digest!=Digests.Combine(list.Select(b=>b.Digest))) throw new InvalidDataException();
        }
        Publications++;
        if(loseAck) throw new TimeoutException();
        return Task.CompletedTask;
    }
    public Task Fail(Grant grant,string code,CancellationToken ct)
    {
        Failures++;
        return Task.CompletedTask;
    }
}
