using System.Data;
using System.Net;
using System.Net.Http.Json;
using HWJY.Marketing.Contracts;
using Hwjy.Public.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using MySqlConnector;
using ZhonTai.Admin.Core.Consts;
using ZhonTai.Admin.Core.Db.Transaction;
using ZhonTai.Admin.Core.Dto;
using ZhonTai.Admin.Core.Exceptions;
using ZhonTai.Admin.Core.Handlers;
using ZhonTai.Admin.Domain.Role;
using ZhonTai.Admin.Services;
using ZhonTai.Admin.Services.User;
using ZhonTai.DynamicApi;
using ZhonTai.DynamicApi.Attributes;

namespace HWJY.Marketing.CampaignDesign;

[DynamicApi(Area = AdminConsts.AreaName), RequestSizeLimit(65536), OperationMetadataOnly]
public class CampaignOpsService(UnitOfWorkManagerCloud manager, IUserService users,
    IHttpContextAccessor http, IHostEnvironment environment) : BaseService, IDynamicApi
{
    public static bool Selected => Environment.GetEnvironmentVariable("HWJY_MKT05")=="synthetic-210"
        && Environment.GetEnvironmentVariable("HWJY_PUB01")=="1"
        && Environment.GetEnvironmentVariable("HWJY_FORMAL_PROFILE")==null
        && Environment.GetEnvironmentVariable("HWJY_I01")==null
        && Environment.GetEnvironmentVariable("HWJY_G1_LOCAL")==null
        && Environment.GetEnvironmentVariable("HWJY_PRODUCT_LOCAL")=="v1"
        && Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")=="Development"
        && Guid.TryParse(Environment.GetEnvironmentVariable("HWJY_PUB01_SERVER"),out var server) && server!=Guid.Empty;

    // The current ICatalog validates its own route. Never rewrite the incoming request path.
    // Use the authenticated loopback API outside of the write transaction, with no redirects.
    sealed record Envelope(bool Success,CatalogRow? Data);
    static readonly HttpClient Client=new(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false,UseCookies=false})
        {Timeout=TimeSpan.FromSeconds(5)};
    async Task<CatalogRow> Product(HttpContext ctx,string org,string id)
    {
        if(!long.TryParse(id,out var key) || key<=0 || id!=key.ToString()) throw DesignStore.Denied();
        using var request=new HttpRequestMessage(HttpMethod.Get,
            $"http://127.0.0.1:{ctx.Connection.LocalPort}/api/admin/catalog/detail?kind=product&id={id}&expectedOrgId={org}");
        request.Headers.Add("Authorization",ctx.Request.Headers.Authorization.ToString());
        try
        {
            using var response=await Client.SendAsync(request,ctx.RequestAborted);
            if((int)response.StatusCode>=500) throw new HttpRequestException();
            if(!response.IsSuccessStatusCode)throw DesignStore.Denied();
            var reply=await response.Content.ReadFromJsonAsync<Envelope>();
            if(reply is not {Success:true,Data:{Enabled:true}} || reply.Data.Id!=id)
                throw ResultOutput.Exception("商品、单位或授权失效","Mkt05.Product");
            return reply.Data;
        }
        catch(Exception ex) when(ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {throw ResultOutput.Exception("目录不可用，请稍后重试","Mkt05.Catalog",503);}
    }

    async Task<T> Run<T>(string action,CampaignRequest q,Func<DesignStore,string[],CatalogRow?,T> call)
    {
        var ctx=http.HttpContext!;
        ctx.Response.Headers["X-Trace-Id"]=ctx.TraceIdentifier;
        ctx.Response.Headers.CacheControl="private, no-store";
        if(!Selected || !environment.IsDevelopment() || ctx.Connection.RemoteIpAddress is not {} ip ||
            !IPAddress.IsLoopback(ip) || ctx.Connection.LocalIpAddress?.Equals(IPAddress.Loopback)!=true ||
            !int.TryParse(Environment.GetEnvironmentVariable("HWJY_CAMPAIGN_PORT"),out var port) ||
            port is <1024 or >65535 || ctx.Connection.LocalPort!=port || User.Id<=0 || (User.TenantId??0)!=0)
            throw DesignStore.Denied();
        var scope=await users.GetDataPermissionAsync(ctx.Request.Path.Value);
        if(scope==null || scope.OrgId<=0 || scope.DataScope!=DataScope.Dept ||
            scope.OrgIds?.Contains(scope.OrgId)!=true || action!="scope" && q.Org!=scope.OrgId.ToString())throw DesignStore.Denied();
        CatalogRow? row=null;
        if(action=="edit" && q.Op is "save" or "create" && q.Plan?.Item is {} selected)
            row=await Product(ctx,q.Org,selected.Product);
        else if(action=="scan" || action=="release" && q.Op is "publish" or "resume" ||
           action=="edit" && q.Op=="submit" || action=="trial" && !string.IsNullOrEmpty(q.Product))
            row=await Product(ctx,q.Org,q.Product);
        using var work=manager.Begin(DbKeys.AdminDb,isolationLevel:IsolationLevel.ReadCommitted);
        try
        {
            var store=new DesignStore((MySqlTransaction)work.GetOrBeginTransaction(),User.Id,scope.OrgId);
            var result=call(store,store.Verify210(action),row);
            work.Commit();
            return result;
        }
        catch(AppException){work.Rollback();throw;}
        catch(MySqlException ex) when(ex.Number is 1062 or 1205 or 1213)
        {work.Rollback();throw ResultOutput.Exception("编号、请求或版本冲突，请刷新","Mkt05.Conflict",409);}
        catch(Exception ex)
        {
            work.Rollback();
            Console.Error.WriteLine("Mkt05 {0} {1} {2} {3}",action,ctx.TraceIdentifier,ex.GetType().Name,(ex as MySqlException)?.Number);
            throw ResultOutput.Exception("操作失败，请按追踪号核查","Mkt05.Storage");
        }
    }
    Task<CampaignResult> Execute(string action,CampaignRequest q)
    {
        var ctx=http.HttpContext!;
        if(!Guid.TryParseExact(ctx.Request.Headers["Idempotency-Key"].ToString(),"D",out var key) || key==Guid.Empty)
            throw ResultOutput.Exception("缺少请求编号","Mkt05.Key");
        return Run(action,q,(s,_,row)=>s.Execute210(action,q,key,ctx.TraceIdentifier,row));
    }
    [HttpGet] public Task<OpsScope> ScopeAsync()=>Run("scope",new(),(s,a,_)=>s.Scope210(a));
    [HttpPost] public Task<CampaignList> ListAsync([FromBody] CampaignRequest q)=>Run("list",q,(s,_,_)=>s.List210(q));
    [HttpPost] public Task<CampaignDetail> DetailAsync([FromBody] CampaignRequest q)=>Run("detail",q,(s,_,_)=>s.Detail210(q));
    [HttpPost] public Task<OpeningList> FactsAsync([FromBody] CampaignRequest q)=>Run("facts",q,(s,_,_)=>s.Facts210(q));
    [HttpPost] public Task<CampaignResult> TrialAsync([FromBody] CampaignRequest q)=>Execute("trial",q);
    [HttpPost] public Task<CampaignResult> EditAsync([FromBody] CampaignRequest q)=>Execute("edit",q);
    [HttpPost] public Task<CampaignResult> ReviewAsync([FromBody] CampaignRequest q)=>Execute("review",q);
    [HttpPost] public Task<CampaignResult> ReleaseAsync([FromBody] CampaignRequest q)=>Execute("release",q);
    [HttpPost] public Task<CampaignResult> ScanAsync([FromBody] CampaignRequest q)=>Execute("scan",q);
    [HttpPost] public Task<CampaignResult> FulfillAsync([FromBody] CampaignRequest q)=>Execute("fulfill",q);
}
