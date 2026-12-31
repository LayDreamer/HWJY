using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using HWJY.Marketing.Engagement;
using Hwjy.Messaging;
using Hwjy.Messaging.Contracts;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using MySqlConnector;
using Yitter.IdGenerator;
using ZhonTai.DynamicApi;
using ZhonTai.DynamicApi.Attributes;

static string Env(string key)=>Environment.GetEnvironmentVariable("MKT02_"+key)??throw new InvalidOperationException(key);
if(Env("PROFILE")!="isolated" || Environment.GetEnvironmentVariable("HWJY_FORMAL_PROFILE")!=null ||
    !Guid.TryParse(Env("UUID"),out var uuid) || !uint.TryParse(Env("PORT"),out var port) || port is <34306 or >34379)
    throw new InvalidOperationException("Dedicated instance required");
var connection=new MySqlConnectionStringBuilder {Server="127.0.0.1",Port=port,Database="hwjy_mkt02",UserID="mkt02_app",
    Password=Env("DB"),SslMode=MySqlSslMode.Required,AllowUserVariables=false};
using var db=new FreeSql.FreeSqlBuilder().UseConnectionString(FreeSql.DataType.MySql,connection.ConnectionString)
    .UseAutoSyncStructure(false).Build();
if(db.Ado.ExecuteScalar("SELECT @@server_uuid")?.ToString()!=uuid.ToString()) throw new InvalidOperationException("Identity");
YitIdHelper.SetIdGenerator(new IdGeneratorOptions(23));
if(args.Contains("--probe")) {await Reliability.Run(db);return;}
var builder=WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.WebHost.UseUrls("http://127.0.0.1:19602");
var services=builder.Services;
services.AddSingleton(db);
services.AddSingleton<IEvidence,Fixtures>();
services.AddScoped<EngagementService>();
services.AddSingleton<IConsumer,Projection>();
builder.Configuration["ReliableMessaging:Enabled"]="true";
Registration.AddReliableMessaging(services,builder.Configuration,true,_=>db);
services.AddHttpContextAccessor();
services.AddControllers().ConfigureApplicationPartManager(parts=>{
    parts.ApplicationParts.Clear();
    parts.ApplicationParts.Add(new Microsoft.AspNetCore.Mvc.ApplicationParts.AssemblyPart(typeof(DeskService).Assembly));
});
services.AddDynamicApi(o=>o.FormatResult=false);
var signing=new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(64));
var issuer="mkt02-"+uuid;
services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o=>{
    o.MapInboundClaims=false;
    o.TokenValidationParameters=new() {ValidIssuer=issuer,ValidAudience="desk",IssuerSigningKey=signing,
        ValidateIssuerSigningKey=true,ValidateLifetime=true,ClockSkew=TimeSpan.Zero};
});
services.AddAuthorization();
var app=builder.Build();
var auth=Env("BOOT");
if(auth.Length<48) throw new InvalidOperationException("Bootstrap");
app.Use(async (context,next)=>{
    context.Response.Headers.CacheControl="no-store";
    context.Response.Headers["X-Trace-Id"]=context.TraceIdentifier;
    if(context.Request.Host.Host!="127.0.0.1" || context.Request.Headers.Origin is {Count:>0} origins &&
        origins.ToString()!="http://127.0.0.1:19602"){context.Response.StatusCode=403;return;}
    try { await next(); }
    catch(Exception ex)
    {
        var code=ex is Refusal?ex.Message:"Storage";
        Console.Error.WriteLine("{0} {1} {2}",context.TraceIdentifier,ex.GetType().Name,(ex as MySqlException)?.Number);
        context.Response.StatusCode=code switch {"Denied"=>403,"Storage"=>503,_=>409};
        await context.Response.WriteAsJsonAsync(new {code});
    }
});
app.UseAuthentication();
app.UseAuthorization();
app.MapPost("/session/{name}",(HttpContext ctx,string name)=>{
    if(ctx.Request.Headers["X-Lab"]!=auth || !Fixtures.Users.ContainsKey(name)) return Results.Forbid();
    var id=Guid.NewGuid().ToString("N");
    Fixtures.Active[id]=name;
    var token=new JwtSecurityToken(issuer,"desk",[new Claim("jti",id)],expires:DateTime.UtcNow.AddMinutes(20),
        signingCredentials:new SigningCredentials(signing,SecurityAlgorithms.HmacSha256));
    return Results.Ok(new {jwt=new JwtSecurityTokenHandler().WriteToken(token)});
});
app.MapPost("/logout",(HttpContext ctx)=>{
    Fixtures.Active.TryRemove(ctx.User.FindFirstValue("jti")??"",out _);
    return Results.Ok();
}).RequireAuthorization();
app.MapPost("/stop",(HttpContext ctx)=>{
    if(ctx.Request.Headers["X-Lab"]!=auth)return Results.Forbid();
    app.Lifetime.StopApplication();
    return Results.Ok();
});
app.MapControllers();
var web=Path.GetFullPath("artifacts/mkt02-web");
if(Directory.Exists(web)) app.UseStaticFiles(new StaticFileOptions {FileProvider=new Microsoft.Extensions.FileProviders.PhysicalFileProvider(web)});
app.MapGet("/ready",()=>"isolated");
await app.RunAsync();

[Authorize,DynamicApi,RequestSizeLimit(8192)]
public class DeskService(IHttpContextAccessor accessor,EngagementService service):IDynamicApi
{
    HttpContext Context=>accessor.HttpContext!;
    Actor Current()=>Fixtures.Active.TryGetValue(Context.User.FindFirstValue("jti")??"",out var name)
        ?Fixtures.Users[name]:throw new Refusal("Denied");
    [HttpPost]
    public object Read([FromBody] DeskQuery query)=>query==null?throw new Refusal("Invalid"):service.Read(Current(),query.Member,query.Page);
    [HttpPost]
    public Reply Execute([FromBody] Command command)=>command==null?throw new Refusal("Invalid"):service.Execute(Current(),
        Guid.TryParseExact(Context.Request.Headers["Idempotency-Key"],"D",out var key)?key:Guid.Empty,command);
}
public record DeskQuery(string Member="",int Page=1);
