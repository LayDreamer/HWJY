using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using HWJY.Collector.Core;
using HWJY.Collector.Nanda;
using HWJY.Data;

internal static class SourceCheck
{
    internal static string PathFor(ICollectionRuntime runtime)
    {
        var path=Environment.GetEnvironmentVariable("HWJY_G1_SOCKET");
        if(runtime is not ConfiguredRuntime {LoopbackOnly:true} || !Path.IsPathFullyQualified(path??"") ||
           path!.StartsWith(@"\\") || path.StartsWith("//")) throw new InvalidOperationException("G1.Environment");
        return path;
    }
    internal static void CheckFailure(string line)
    {
        if(!line.StartsWith("Denied ",StringComparison.Ordinal)) return;
        var code=line[7..];
        throw new InvalidDataException(Regex.IsMatch(code,@"\AG1\.[a-zA-Z.]{1,60}\z")?code:
            Regex.IsMatch(code,@"\AMySQL\.[0-9]{1,5}\z")?"G1."+code:"G1.Agent");
    }
    internal static async Task<ProbeRow[]> Inspect(ICollectionRuntime runtime,SourceProfile p,ApprovedKeys keys,
        int revision,string task,CancellationToken stop)
    {
        // G1-02/03 fixed Lab has a separate, synthetic-only runtime.
        if(runtime.Local)
        {
            await using var lab=(NandaSnapshot)await NandaSnapshot.Open(runtime.Reader(p),p,stop,keys);
            foreach(var obj in p.Objects)
                if((await lab.Inspect(obj,stop)).Count>obj.Limits.Rows) throw new InvalidDataException("G1.Budget");
            await lab.Verify(stop);
            return lab.Checks.ToArray();
        }
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(TimeSpan.FromSeconds(60));
        using var socket=new Socket(AddressFamily.Unix,SocketType.Stream,ProtocolType.Unspecified);
        await socket.ConnectAsync(new UnixDomainSocketEndPoint(PathFor(runtime)),limit.Token);
        using var stream=new NetworkStream(socket);
        using var reader=new StreamReader(stream);
        using var writer=new StreamWriter(stream){AutoFlush=true};
        var channel=ProbeContract.Channel();
        var req=ProbeContract.Issue(p,task,revision,keys);
        await writer.WriteLineAsync(JsonSerializer.Serialize(new[]{"inspect",channel.Request(req)}).AsMemory(),limit.Token);
        var line=await reader.ReadLineAsync(limit.Token)??throw new InvalidDataException("G1.AgentDisconnected");
        CheckFailure(line);
        return channel.Accept(req,"",line,p,ProbeContract.Now);
    }
    internal static void Record(Sql db,long org,SourceProfile p,int revision,ProbeRow[]? rows,string reason="Unavailable")
    {
        db.Write("START TRANSACTION");
        try
        {
            if(SourcePolicy.Revision(db,p,org)!=revision ||
                db.Number("SELECT version_no FROM int_nd_setting WHERE alias_name=@p0 AND enabled=1 FOR UPDATE",p.Alias)!=p.ProfileVersion)
                throw new InvalidDataException("G1.StaleProof");
            foreach(var obj in p.Objects)
            {
                var result=rows?.Single(x=>x.Id==obj.Id).Plan??"Disabled "+reason;
                db.Write("""
                    INSERT INTO int_nd_plan VALUES(@p0,@p1,@p2,@p3,UTC_TIMESTAMP(6))
                    ON DUPLICATE KEY UPDATE profile_version=@p2,result=@p3,checked_at=UTC_TIMESTAMP(6)
                    """,p.Alias,obj.Id,p.ProfileVersion,$"R{revision} {result}");
            }
            db.Write("COMMIT");
        }
        catch {db.Write("ROLLBACK");throw;}
    }
}
