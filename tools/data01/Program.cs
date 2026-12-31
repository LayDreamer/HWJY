using HWJY.Collector.Core;
using HWJY.Data;
using HWJY.Data.Data01;
using HWJY.Data.Contracts.Data01;
using MySqlConnector;

var builder=WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(options=>options.Limits.MaxRequestBodySize=262144);
var target=new Trial();
using var data=new LocalData(target);
var service=new Governance(data);
var captured=new Governance(data,new("T1","E1","S2","product-proof",71));
var app=builder.Build();
var sessions=new Dictionary<string,Scope>();
foreach(var (name,tenant,org,grants) in new[]{
    ("maker","T1","E1","read edit run export"),("checker","T1","E1","read approve"),
    ("limited","T1","E1","read"),("outside","T1","E2","read edit run approve export"),
    ("other","T2","E1","read edit run approve export"),("second","T1","E1","read approve")})
    sessions.Add("Bearer "+Trial.Required("D01_"+name),new(tenant,org,name,grants.Split(' ')));
var revoked=new HashSet<string>();
using var sync=new ReaderWriterLockSlim();
app.Use(async (ctx,next)=>{
    ctx.Response.Headers.CacheControl="no-store";
    ctx.Response.Headers["X-Content-Type-Options"]="nosniff";
    if(ctx.Request.Path.StartsWithSegments("/api"))
    {
        var auth=ctx.Request.Headers.Authorization.ToString();
        if(!sessions.TryGetValue(auth,out var user)){ctx.Response.StatusCode=401;return;}
        ctx.Items["scope"]=user;
        try {await next();}
        catch(Reject error)
        {
            ctx.Response.StatusCode=error.Message=="Forbidden"?403:409;
            await ctx.Response.WriteAsJsonAsync(new {code=error.Message,traceId=ctx.TraceIdentifier});
        }
        catch(Exception error)
        {
            Console.WriteLine("request "+ctx.TraceIdentifier+" "+error.GetType().Name+" "+(error as MySqlException)?.Number);
            ctx.Response.StatusCode=500;
            await ctx.Response.WriteAsJsonAsync(new {code="Internal",traceId=ctx.TraceIdentifier});
        }
    }
    else await next();
});
object Execute(HttpContext c,Func<Scope,object> operation)
{
    var scope=(Scope)c.Items["scope"]!;
    bool exclusive=c.Request.Path.Value!.EndsWith("/fixture/revoke",StringComparison.Ordinal);
    if(exclusive)sync.EnterWriteLock();else sync.EnterReadLock();
    try
    {
        if(revoked.Contains(scope.Actor))throw new Reject("Forbidden");
        return new {data=operation(scope),traceId=c.TraceIdentifier,version="D01.v1"};
    }
    finally {if(exclusive)sync.ExitWriteLock();else sync.ExitReadLock();}
}
var api=app.MapGroup("/api/data01/v1");
api.MapGet("/me",(HttpContext c)=>Execute(c,s=>s));
api.MapPost("/query",(HttpContext c,Filter q)=>Execute(c,s=>service.Query(s,q)));
api.MapPost("/export",(HttpContext c,Filter q)=>Execute(c,s=>service.Query(s,q,true)));
api.MapPost("/command",(HttpContext c,Change input)=>Execute(c,s=>service.Change(s,input,
    Guid.TryParse(c.Request.Headers["Idempotency-Key"],out var key)?key:Guid.Empty)));
api.MapPost("/capture/{id:long}",(HttpContext c,long id)=>Execute(c,s=>captured.Queue(s,id)));
api.MapPost("/replay/{id:long}",(HttpContext c,long id)=>Execute(c,s=>service.Queue(s,id)));
if(Trial.Required("D01_FAULT")=="enabled")
{
    api.MapPost("/fixture/revoke",(HttpContext c)=>Execute(c,s=>s.Actor=="maker"?revoked.Add("second"):throw new Reject("Forbidden")));
}
app.UseDefaultFiles();
app.UseStaticFiles();
using var stop=new CancellationTokenSource();
var worker=Task.Run(async ()=>{
    while(!stop.IsCancellationRequested)
    {
        try {if(captured.Step("T1","E1","S2") || service.Step("T1","E1","S1","Nanda","ETS","NC","EAS","OA"))continue;}
        catch(Exception ex){Console.WriteLine("worker "+ex.GetType().Name+" "+(ex as MySqlException)?.Number+" "+ex.StackTrace?.Split('\n').FirstOrDefault(x=>x.Contains("Data01")));}
        await Task.Delay(180);
    }
});
app.Lifetime.ApplicationStopping.Register(stop.Cancel);
await app.RunAsync("http://127.0.0.1:19641");
await worker;

// Only the synthetic instance created by the launcher. No legacy connection paths.
sealed class Trial : ICollectionRuntime
{
    public static string Required(string key)=>Environment.GetEnvironmentVariable(key) is {Length:>0} value?value:throw new InvalidOperationException(key);
    public RuntimeSettings Settings {get;}=new(1,1,1,"data01_main","","data01_ods",
        [new("product-proof","S2",71,"mock",[new(717,"Product","id","company","at",
            ["id","company","at","pcode","spec","unit","qty","document"])],1,100,10,1,"GovernanceOnly")],new());
    public int ApiPort=>19641;
    public bool Local=>true;
    public bool Extended=>false;
    public string TargetPrefix=>"data01_lab";
    public string Connection(string db,string account)
    {
        if(db!=Settings.Main && db!=Settings.Ods)throw new InvalidOperationException();
        return new MySqlConnectionStringBuilder{Server="127.0.0.1",Port=39641,UserID="data01",Database=db,
            Password=Required("D01_DB"),AllowPublicKeyRetrieval=true,SslMode=MySqlSslMode.Preferred,
            CharacterSet="utf8mb4",ConnectionTimeout=4}.ConnectionString;
    }
    public MySqlConnection Open(string db,string account)
    {
        var conn=new MySqlConnection(Connection(db,account));
        try{conn.Open();Verify(conn,db,account);return conn;}catch{conn.Dispose();throw;}
    }
    public void Verify(MySqlConnection connection,string db,string account,MySqlTransaction? tx=null)
    {
        using var command=new MySqlCommand("SELECT CONCAT(@@server_uuid,'/',DATABASE(),'/',SUBSTRING_INDEX(CURRENT_USER(),'@',1))",connection,tx);
        if(command.ExecuteScalar()?.ToString()!=Required("D01_UUID")+"/"+db+"/data01")throw new InvalidOperationException("Instance");
    }
    private int injected;
    public void Probe(string phase)
    {
        if(phase=="after-main" && Required("D01_FAULT")=="enabled" && Interlocked.Exchange(ref injected,1)==0)
            throw new IOException("Synthetic confirmation loss");
    }
    public Guid Server(SourceProfile p)=>throw new NotSupportedException();
    public string Family(SourceProfile p)=>throw new NotSupportedException();
    public string Group(SourceProfile p)=>throw new NotSupportedException();
    public IReadRoster Roster=>throw new NotSupportedException();
    public SourceProfile Source(string alias)=>throw new NotSupportedException();
    public SourceProfile Legacy(SourceProfile p,string h)=>throw new NotSupportedException();
    public MySqlConnection Reader(SourceProfile p)=>throw new NotSupportedException();
    public MySqlConnection Agent(SourceProfile p)=>throw new NotSupportedException();
}
