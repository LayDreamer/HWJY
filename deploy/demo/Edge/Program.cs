using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;

var builder=WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(k=>k.Limits.MaxRequestBodySize=2*1024*1024);
var app=builder.Build();
var http=new HttpClient(new HttpClientHandler {AllowAutoRedirect=false, UseCookies=false, UseProxy=false}) {Timeout=TimeSpan.FromSeconds(45)};
// The three G1 instances retain the original internal port, UUID and data path.
foreach (var (port,host) in new[]{(35491,"source"),(35492,"ods"),(35493,"g1main")})
    _=Forward(port,host,app.Lifetime.ApplicationStopping);
var sessions=new Dictionary<int,(string Token,DateTimeOffset Until)>();
var gate=new SemaphoreSlim(1);
var services=new Dictionary<string,(int Port,string Actor)>{
    ["nanda"]=(18492,"operator"), ["unit-review"]=(42020,"maker"),
    ["catalog"]=(42050,"catalogdemo"), ["code-trace"]=(42010,"ctalpha"),
    ["stocktake"]=(42030,"owner"), ["channel"]=(42030,"owner"),
    ["integration"]=(42030,"owner"), ["campaign-design"]=(42040,"editor"),
    ["data01"]=(19641,"maker")
};
app.MapGet("/ready",()=>Results.Ok());
app.Run(async context=>{
    var request=context.Request;
    var path=request.Path.Value ?? "";
    var output=context.Response;
    output.Headers.CacheControl="no-store";
    if(request.Method is not ("GET" or "POST") ||
       !Regex.IsMatch(path,@"^/api/(admin/[a-z-]+/[a-z0-9-]+|data01/v1/(me|query|command|export|capture/[0-9]+|replay/[0-9]+))$") ||
       !services.TryGetValue(path.StartsWith("/api/data01/")?"data01":path.Split('/')[3],out var target)){
        output.StatusCode=404;return;
    }
    if (!AuthenticationHeaderValue.TryParse(request.Headers.Authorization,out var auth) ||
        !auth.Scheme.Equals("Bearer",StringComparison.OrdinalIgnoreCase)){output.StatusCode=401;return;}
    try{
        // No password, key or downstream token is returned to the browser.
        using var check=new HttpRequestMessage(HttpMethod.Get,"http://api:18010/api/admin/auth/get-user-menus");
        check.Headers.Authorization=auth;
        using var reply=await http.SendAsync(check);
        if(!reply.IsSuccessStatusCode||!reply.Headers.TryGetValues("X-Hwjy-Local-Access",out var flags)||
            flags.SingleOrDefault()!="synthetic-v1"){output.StatusCode=403;return;}
        using var json=JsonDocument.Parse(await reply.Content.ReadAsStreamAsync());
        var root=json.RootElement;
        var group=target.Port switch {18492=>"demoCollection",42020 or 42050 or 19641=>"demoGovernance",_=>"demoMarketing"};
        if(!root.TryGetProperty("success",out var success)||success.ValueKind!=JsonValueKind.True||
           !root.GetProperty("data").EnumerateArray().Any(x=>x.TryGetProperty("name",out var n)&&n.GetString()==group &&
               x.GetProperty("id").ToString()==(group=="demoCollection"?"8900100":group=="demoGovernance"?"8900200":"8900300"))){
            output.StatusCode=403;return;
        }
        using var call=new HttpRequestMessage(new HttpMethod(request.Method),"http://127.0.0.1:"+target.Port+path+request.QueryString);
        if(request.Method=="POST"){
            if(!request.HasJsonContentType()){output.StatusCode=415;return;}
            call.Content=new StreamContent(request.Body);
            call.Content.Headers.ContentType=new("application/json");
        }
        foreach(var key in new[]{"Idempotency-Key","X-Request-Id","X-Idempotency-Key","If-Match","Accept-Language"})
            if(request.Headers.TryGetValue(key,out var v))call.Headers.TryAddWithoutValidation(key,v.ToArray());
        var token=await Session(target.Port,target.Actor);
        call.Headers.Authorization=new("Bearer",token);
        using var response=await http.SendAsync(call);
        if(response.StatusCode==HttpStatusCode.Unauthorized){
            await gate.WaitAsync();
            try{if(sessions.GetValueOrDefault(target.Port).Token==token)sessions.Remove(target.Port);}finally{gate.Release();}
            output.StatusCode=503;return; // Never retry a write.
        }
        output.StatusCode=(int)response.StatusCode;
        output.ContentType=response.Content.Headers.ContentType?.ToString()??"application/json";
        await response.Content.CopyToAsync(output.Body);
    }catch(Exception ex){Console.WriteLine("Request "+target.Port+" "+ex.GetType().Name);if(!output.HasStarted) output.StatusCode=503;}
});
await app.RunAsync("http://0.0.0.0:19090");

async Task<string> Session(int port,string actor){
    if(port==19641)return File.ReadAllText("/keys/data01");
    await gate.WaitAsync();
    try{
        if(sessions.TryGetValue(port,out var cached)&&cached.Until>DateTimeOffset.UtcNow)return cached.Token;
        using var login=await http.PostAsJsonAsync($"http://127.0.0.1:{port}/api/admin/auth/login",
            new {userName=actor,password=File.ReadAllText("/keys/"+actor),accountType=1});
        using var json=JsonDocument.Parse(await login.Content.ReadAsStreamAsync());
        if(!login.IsSuccessStatusCode || !json.RootElement.GetProperty("success").GetBoolean())
            throw new InvalidOperationException("Session denied");
        var data=json.RootElement.GetProperty("data");
        var token=data.GetProperty("accessToken").GetString()!;
        var life=data.TryGetProperty("accessTokenLifeTime",out var lifetime)&&lifetime.TryGetInt32(out var seconds)?seconds:600;
        sessions[port]=(token,DateTimeOffset.UtcNow.AddSeconds(Math.Clamp(life-60,10,1800)));
        return token;
    }finally{gate.Release();}
}
static async Task Forward(int port,string target,CancellationToken stop){
    using var l=new TcpListener(IPAddress.Loopback,port);
    l.Start();
    while(!stop.IsCancellationRequested){
        var incoming=await l.AcceptTcpClientAsync(stop);
        _=Pipe(incoming,target,stop);
    }
}
static async Task Pipe(TcpClient client,string target,CancellationToken stop){
    using var outgoing=new TcpClient();
    using(client)try{
        await outgoing.ConnectAsync(target,3306,stop);
        var a=client.GetStream();var b=outgoing.GetStream();
        await Task.WhenAny(a.CopyToAsync(b,stop),b.CopyToAsync(a,stop));
    }catch(IOException){}catch(SocketException){}
}
