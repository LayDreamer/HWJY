using System.Data;
using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using MySqlConnector;
using ZhonTai.Admin.Core.Consts;
using ZhonTai.Admin.Core.Db.Transaction;
using ZhonTai.Admin.Core.Dto;
using ZhonTai.Admin.Domain.Role;
using ZhonTai.Admin.Services;
using ZhonTai.Admin.Services.User;
using ZhonTai.DynamicApi;
using ZhonTai.DynamicApi.Attributes;

namespace HWJY.Marketing.Stocktake;

/// <summary>盘点、三方对账及期初预检（仅独立验收）</summary>
[DynamicApi(Area = AdminConsts.AreaName)]
public class StocktakeService(UnitOfWorkManagerCloud manager, IUserService users, IHttpContextAccessor http,
    IHostEnvironment environment) : BaseService, IDynamicApi
{
    [HttpGet]
    public Task<ScopeView> ScopeAsync() => Run("scope",null,(_,a) =>
        new ScopeView(a.Org.ToString(),a.Subject.ToString(),a.Duty,a.Actions()));

    [HttpPost]
    public Task<PageView> PageAsync([FromBody] StockPageInput input) =>
        Run("page",input?.ExpectedOrgId,(store,_)=>store.Page(input!));

    [HttpPost]
    public Task<DetailView> DetailAsync([FromBody] DetailInput input) =>
        Run("detail",input?.ExpectedOrgId,(store,_)=>store.Detail(input!));

    [HttpPost]
    public Task<Receipt> CreateAsync([FromBody] CreateInput input) => Write("create",input?.ExpectedOrgId,input!);

    [HttpPost]
    public Task<Receipt> ReportAsync([FromBody] ReportInput input) => Write("report",input?.ExpectedOrgId,input!);

    [HttpPost]
    public Task<Receipt> ReviewAsync([FromBody] ReviewInput input) => Write("review",input?.ExpectedOrgId,input!);

    [HttpPost]
    public Task<Receipt> PrecheckAsync([FromBody] CheckInput input) => Write("precheck",input?.ExpectedOrgId,input!);

    private Task<Receipt> Write(string operation,string? org,object input)
    {
        Guid Key()
        {
            if (!Guid.TryParseExact(http.HttpContext!.Request.Headers["Idempotency-Key"].ToString(),"D",out var key) || key==Guid.Empty)
                throw new StockFault("Key","Idempotency-Key","请提供唯一请求标识");
            return key;
        }
        JointReview? proof = null;
        return Run(operation,org,(store,_) => store.Execute(operation,Key(),input,proof),
            JointReview.Checks(input) ? store => store.Inspect(operation,Key(),input) : null,
            result => proof = result);
    }

    private async Task<T> Run<T>(string operation,string? expected,Func<Store,Access,T> body,
        Func<Store,Sheet?>? inspect = null, Action<JointReview>? verified = null)
    {
        var context = http.HttpContext!;
        context.Response.Headers.CacheControl = "no-store, private";
        try
        {
            if (!StocktakeLab.Enabled(environment) || User.Id<=0 || (User.TenantId ?? 0)!=0 ||
                context.Connection.RemoteIpAddress is not { } ip || !IPAddress.IsLoopback(ip))
                throw Access.Denied();
            var scope = await users.GetDataPermissionAsync(context.Request.Path.Value);
            if (scope == null || scope.OrgId<=0 || scope.DataScope!=DataScope.Dept ||
                scope.OrgIds?.Contains(scope.OrgId)!=true || operation!="scope" && expected!=scope.OrgId.ToString())
                throw Access.Denied();
            context.Items["P0.AuthorizedOrg"] = scope.OrgId;
            TResult Local<TResult>(Func<Store,Access,TResult> action)
            {
                using var uow = manager.Begin(DbKeys.AdminDb,isolationLevel:IsolationLevel.ReadCommitted);
                try
                {
                    var db = new Session((MySqlTransaction)uow.GetOrBeginTransaction());
                    db.Verify();
                    var actor = Access.Resolve(db,User.Id,scope.OrgId,operation);
                    var result = action(new Store(db,actor),actor);
                    uow.Commit();
                    return result;
                }
                catch { uow.Rollback(); throw; }
            }
            // Finish the read transaction before contacting either upstream service.
            // The write transaction rechecks grants, source and revision under row locks.
            if (inspect != null && Local((store,_) => inspect(store)) is { } task)
            {
                var proof = await JointClient.VerifyAsync(task,context.RequestAborted);
                verified!(proof);
                context.Response.Headers["X-A05-Checks"] = proof.Calls.ToString();
            }
            return Local(body);
        }
        catch (StockFault e)
        {
            int status = e.Code switch
            {
                "Scope" or "Expired" or "Self" or "Review" => 403,
                "Conflict" or "Stale" or "Frozen" or "Authority" or "Repeat" => 409,
                "Missing" => 404,
                "Upstream" => 503,
                _ => 400
            };
            throw ResultOutput.Exception($"{e.Field} · {e.Message}","ST."+e.Code,status);
        }
        catch (Exception e) when (e.GetBaseException() is MySqlException { Number:1062 })
        {
            throw ResultOutput.Exception(operation=="report" ? "lines · 实物已关联本期其他盘点或请求重复" :
                "plan · 同范围任务或请求已存在，请查询原单","ST.Duplicate",409);
        }
        catch (Exception e) when (e.GetBaseException() is MySqlException { Number:1205 or 1213 })
        {
            throw ResultOutput.Exception("原单正在办理，请沿用请求标识重试","ST.Busy",409);
        }
        catch (Exception)
        {
            throw ResultOutput.Exception("服务异常，请按追踪号核查并沿用原请求标识","ST.Unavailable",500);
        }
    }
}
