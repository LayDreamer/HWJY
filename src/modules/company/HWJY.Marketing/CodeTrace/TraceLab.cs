using System.Security.Cryptography;
using System.Text;
using HWJY.Marketing.Contracts;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MySqlConnector;
using ZhonTai.Admin.Core.Configs;

namespace HWJY.Marketing.CodeTrace;

public static class TraceLab
{
    // No fallback to the normal host, its default connections or live source profiles.
    public static void AddTraceLab(this IServiceCollection services,IHostEnvironment env,DbConfig main,int apiPort)
    {
        if(!env.IsDevelopment() || Environment.GetEnvironmentVariable("HWJY_CT_LAB")!="isolated" ||
           apiPort is <42010 or >=44000 || main.Dbs?.Length!=1 ||
           !Guid.TryParse(Environment.GetEnvironmentVariable("CT_LAB_UUID"),out var uuid))
            throw new InvalidOperationException("CT.Disabled");
        foreach(var (cfg,name,account) in new[]{(main,"ct_main","ct_app"),(main.Dbs[0],"ct_log","ct_log")})
        {
            var cs=new MySqlConnectionStringBuilder(cfg.ConnectionString);
            if(cs.Server!="127.0.0.1" || cs.Port is <38000 or >=42000 || cs.Database!=name || cs.UserID!=account ||
               cs.SslMode!=MySqlSslMode.Required || cfg.CreateDb || cfg.SyncData || cfg.SyncUpdateData || cfg.GenerateData || cfg.SyncStructure)
                throw new InvalidOperationException("CT.Target");
            using var connection=new MySqlConnection(cs.ConnectionString);
            connection.Open();
            using var check=new MySqlCommand("SELECT CONCAT(@@server_uuid,'/',DATABASE(),'/',CURRENT_USER(),'/',@@port)",connection);
            if(check.ExecuteScalar()?.ToString()!=$"{uuid}/{name}/{account}@%/{cs.Port}") throw new InvalidOperationException("CT.Identity");
        }
        services.AddSingleton(new Probes(Convert.FromHexString(Environment.GetEnvironmentVariable("CT_INDEX_KEY")??"")));
        services.AddSingleton<SampleTraceSource>();
        services.AddScoped<TraceAccess>();
        services.AddScoped<TraceOperations>();
        services.AddScoped<ICodeTrace>(sp=>sp.GetRequiredService<TraceOperations>());
    }
}

internal sealed class Probes : IDisposable
{
    private readonly byte[] key;
    private readonly MemoryCache cache=new(new MemoryCacheOptions { SizeLimit=2048 });
    internal Probes(byte[] secret) => key=secret.Length==32 ? secret : throw new InvalidOperationException("CT.Configuration");
    public TraceResult Issue(Actor actor,TraceResult result,string raw)
    {
        if(result.Status=="Identified") return result;
        var id=Guid.NewGuid().ToString("D");
        var snapshot=result;
        if(string.IsNullOrEmpty(result.CodeId))
        {
            var bytes=Encoding.UTF8.GetBytes($"{actor.SubjectId}/{actor.OrgId}/{raw}");
            snapshot=result with { SourceKey=Convert.ToHexString(HMACSHA256.HashData(key,bytes)) };
            CryptographicOperations.ZeroMemory(bytes);
        }
        cache.Set((actor,id),snapshot,new MemoryCacheEntryOptions().SetSize(1).SetAbsoluteExpiration(TimeSpan.FromMinutes(10)));
        return result with { ProbeId=id };
    }
    public TraceResult? Get(Actor actor,string? id) => id==null?null:cache.Get<TraceResult>((actor,id));
    public void Dispose() { cache.Dispose(); CryptographicOperations.ZeroMemory(key); }
}
