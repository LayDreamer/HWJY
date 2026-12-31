using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace HWJY.Collector.Core;

// The fingerprint also covers instance, database, company, server UUID, organization,
// effective roster, profile version, paging and the complete field directory.
public sealed record ProbeRequest(string Alias,string TaskKey,string Fingerprint,int Revision,int Version,
    int Page,int Timeout,int Retries,ApprovedKeys Keys,string Nonce,long Issued,string RangeDigest);
public sealed record ProbeRow(long Id,string Schema,int Count,string Plan);
public sealed record ProbeReply(string Request,string Ticket,long Checked,ProbeRow[] Rows);
public sealed record ProbeFrame(string Body,string Mac);

public sealed class ProbeContract
{
    private readonly byte[] secret;
    private int used;
    public ProbeContract(byte[] key)
    {
        if(key.Length!=32) throw new InvalidDataException("G1.Channel");
        secret=key;
    }
    public static ProbeContract Channel() => new(Convert.FromHexString(
        Environment.GetEnvironmentVariable("HWJY_G1_CHANNEL")??throw new InvalidDataException("G1.Channel")));
    public static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    public static ProbeRequest Issue(SourceProfile p,string job,int revision,ApprovedKeys keys,string range="") =>
        new(p.Alias,job,p.Fingerprint,revision,p.ProfileVersion,p.Page,p.Timeout,p.Retries,keys,
            Convert.ToHexString(RandomNumberGenerator.GetBytes(24)),Now,range);
    private byte[] Mac(string kind,string body) =>
        HMACSHA256.HashData(secret,Encoding.UTF8.GetBytes("nd-v2/"+kind+"/"+body));
    private string Seal<T>(string kind,T value)
    {
        var body=JsonSerializer.Serialize(value);
        return JsonSerializer.Serialize(new ProbeFrame(body,Convert.ToHexString(Mac(kind,body))));
    }
    private T Open<T>(string kind,string text)
    {
        var frame=JsonSerializer.Deserialize<ProbeFrame>(text)??throw new InvalidDataException("G1.Frame");
        if(!CryptographicOperations.FixedTimeEquals(Mac(kind,frame.Body),Convert.FromHexString(frame.Mac)))
            throw new InvalidDataException("G1.Identity");
        return JsonSerializer.Deserialize<T>(frame.Body)??throw new InvalidDataException("G1.Frame");
    }
    private record Beat(long Org,string Approval,string[] Sources,long Timestamp,bool Stopped);
    private static string Identity(ConfiguredRuntime runtime,SourceProfile source) =>
        Digests.Hash($"{source.Fingerprint}/{runtime.Server(source)}");
    public string Heartbeat(ConfiguredRuntime runtime,bool stopped) => Seal("beat",
        new Beat(runtime.Settings.Org,runtime.Approval,runtime.Settings.Sources.Select(s=>Identity(runtime,s)).ToArray(),Now,stopped));

    // An absent or unreadable local heartbeat must never take the board offline.
    public static (string? At,string State) ReadBeat(ICollectionRuntime runtime,SourceProfile p)
    {
        try
        {
            if(runtime is ConfiguredRuntime {LoopbackOnly:true} center &&
               Environment.GetEnvironmentVariable("HWJY_G1_SOCKET") is string path &&
               Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\") && !path.StartsWith("//") &&
               new FileInfo(path+".beat") is {Exists:true,Length:<16384})
            {
                var beat=Channel().Open<Beat>("beat",File.ReadAllText(path+".beat"));
                if(beat.Org==center.Settings.Org && beat.Approval==center.Approval &&
                   beat.Sources.Contains(Identity(center,p)) && beat.Timestamp<=Now)
                    return (DateTimeOffset.FromUnixTimeSeconds(beat.Timestamp).UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss"),
                        beat.Stopped?"Stopped":beat.Timestamp<Now-5?"Stale":"Online");
            }
        }
        catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException
            or FormatException or ArgumentException or NullReferenceException) { }
        return (null,"Unknown");
    }

    public string Request(ProbeRequest request)=>Seal("ask",request);
    public ProbeRequest Receive(string frame)
    {
        var r=Open<ProbeRequest>("ask",frame);
        if(r.Issued>Now || r.Issued<Now-60 || r.Nonce.Length!=48 || r.Revision<1)
            throw new InvalidDataException("G1.Expired");
        return r;
    }
    public string Reply(ProbeRequest request,string ticket,ProbeRow[] rows) =>
        Seal("reply",new ProbeReply(Digests.Hash(JsonSerializer.Serialize(request)),ticket,Now,rows));

    // One consumer per outstanding challenge. No previously cached plan can authorize a publication.
    public ProbeRow[] Accept(ProbeRequest request,string ticket,string frame,SourceProfile p,long now)
    {
        var r=Open<ProbeReply>("reply",frame);
        if(r.Request!=Digests.Hash(JsonSerializer.Serialize(request)) || r.Ticket!=ticket ||
           p.Alias!=request.Alias || p.Fingerprint!=request.Fingerprint || p.ProfileVersion!=request.Version ||
           r.Checked<request.Issued || r.Checked>now || r.Checked<now-60 || request.Issued<now-900 ||
           r.Rows.Length!=p.Objects.Length || Interlocked.Exchange(ref used,1)!=0)
            throw new InvalidDataException("G1.StaleProof");
        foreach(var (obj,row) in p.Objects.Zip(r.Rows))
        {
            var expected=obj.Fields.Select(f=>new {Name=f,Type=obj.Columns![f][0],Nullable=obj.Columns[f][1],
                Collation=obj.Columns[f][2],Key=f==obj.Pk?"PRI":""});
            if(row.Id!=obj.Id || row.Schema!=Digests.Hash(JsonSerializer.Serialize(expected)) ||
               row.Count<0 || row.Count>obj.Limits.Rows || (row.Count+p.Page-1L)/p.Page>obj.Limits.MaxBatches ||
               row.Plan.Length>208 || !(row.Plan.StartsWith("Compatible ") || row.Plan.StartsWith("Restricted ")) ||
               !System.Text.RegularExpressions.Regex.IsMatch(row.Plan,@"\A[a-zA-Z0-9_ ,=/.-]+\z"))
                throw new InvalidDataException("G1.Schema."+obj.Name);
        }
        return r.Rows;
    }
}
