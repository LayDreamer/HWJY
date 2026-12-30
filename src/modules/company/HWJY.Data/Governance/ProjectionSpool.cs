using System.Text.Json;

namespace HWJY.Data;

// Finish verifying ODS before opening the main transaction. Temporary files never survive disposal.
internal sealed class ProjectionSpool(string child,long quota) : IDisposable
{
    private readonly FileStream file = new(Path.Combine(Path.GetTempPath(),Path.GetRandomFileName()),
        FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,FileOptions.DeleteOnClose|FileOptions.SequentialScan);
    private readonly List<string> hashes=[];
    private readonly Dictionary<string,List<Observation>> parents=[];
    internal string Child=>child;
    internal void Attach(Publication pub)
    {
        foreach(var pair in parents) pub.Tables[pair.Key]=pair.Value;
        Console.WriteLine($"Spool child={child} bytes={file.Length} rows={Count} parents={parents.Sum(p=>p.Value.Count)}");
    }
    internal long ObjectId {get;private set;}
    internal string Proof => HWJY.Collector.Core.Digests.Hash(child+"/v1/"+string.Concat(hashes));
    public int Count { get; private set; }
    internal void Append(string name,Observation[] batch)
    {
        if(name!=child)
        {
            if(name!="Catgory" || child!="Product") throw new InvalidDataException("G1.Stream");
            if(!parents.TryGetValue(name,out var rows)) parents.Add(name,rows=[]);
            if(rows.Count+batch.Length>10000) throw new InvalidDataException("G1.Budget");
            rows.AddRange(batch);
            hashes.Add(HWJY.Collector.Core.Digests.Hash("parents/"+JsonSerializer.Serialize(batch.Select(r=>r.Id))));
            return;
        }
        using var output=new BinaryWriter(file,System.Text.Encoding.UTF8,true);
        ObjectId=batch[0].ObjectId;
        hashes.Add(HWJY.Collector.Core.Digests.Hash(JsonSerializer.Serialize(batch.Select(r=>r.Id))));
        var encoded=JsonSerializer.Serialize(batch);
        if(file.Position+5+System.Text.Encoding.UTF8.GetByteCount(encoded)>quota) throw new InvalidDataException("G1.Spool");
        output.Write(encoded);
        Count+=batch.Length;
    }
    internal IEnumerable<Publication> Blocks(Publication pub)
    {
        file.Position=0;
        using var input=new BinaryReader(file,System.Text.Encoding.UTF8,true);
        while(file.Position<file.Length)
            yield return pub with { Tables=new(parents){[child]=JsonSerializer.Deserialize<List<Observation>>(input.ReadString())!} };
    }
    public void Dispose()=>file.Dispose();
}
