using System.Data;
using System.Net;
using HWJY.Marketing.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using MySqlConnector;
using ZhonTai.Admin.Core.Consts;
using ZhonTai.Admin.Core.Db.Transaction;
using ZhonTai.Admin.Core.Dto;
using ZhonTai.Admin.Core.Exceptions;
using ZhonTai.Admin.Domain.Role;
using ZhonTai.Admin.Services;
using ZhonTai.Admin.Services.User;
using ZhonTai.DynamicApi;
using ZhonTai.DynamicApi.Attributes;

namespace HWJY.Marketing.CampaignDesign;

/// <summary>活动设计与隔离预演，仅供本机合成候选核验。</summary>
[DynamicApi(Area = AdminConsts.AreaName)]
[RequestSizeLimit(131072)]
public class CampaignDesignService(UnitOfWorkManagerCloud manager, IUserService users,
    IHttpContextAccessor http, IHostEnvironment environment) : BaseService, IDynamicApi
{
    Guid Key()
    {
        if (!Guid.TryParseExact(http.HttpContext!.Request.Headers["Idempotency-Key"].ToString(),"D",out var value) ||
            value == Guid.Empty) throw ResultOutput.Exception("需要唯一的 Idempotency-Key", "M02.Key");
        return value;
    }

    async Task<T> Run<T>(string action, string? expectedOrgId, Func<DesignStore,string[],T> execute)
    {
        var context = http.HttpContext!;
        context.Response.Headers["X-Trace-Id"] = context.TraceIdentifier;
        context.Response.Headers.CacheControl = "private, no-store";
        if (!DesignLab.Enabled(environment) || context.Connection.RemoteIpAddress is not { } ip
            || !IPAddress.IsLoopback(ip) || User.Id <= 0 || (User.TenantId ?? 0) != 0) throw DesignStore.Denied();
        var scope = await users.GetDataPermissionAsync(context.Request.Path.Value);
        if (scope == null || scope.OrgId <= 0 || scope.DataScope != DataScope.Dept || scope.OrgIds?.Contains(scope.OrgId) != true ||
            action != "scope" && scope.OrgId.ToString() != expectedOrgId) throw DesignStore.Denied();
        using var work = manager.Begin(DbKeys.AdminDb,isolationLevel:IsolationLevel.ReadCommitted);
        try
        {
            var store = new DesignStore((MySqlTransaction)work.GetOrBeginTransaction(),User.Id,scope.OrgId);
            var result = execute(store,store.Verify(action));
            work.Commit();
            return result;
        }
        catch (AppException) { work.Rollback(); throw; }
        catch (MySqlException ex) when (ex.Number is 1213 or 1205)
        {
            work.Rollback();
            throw ResultOutput.Exception("记录正在更新，请刷新后重试", "M02.Stale");
        }
        catch (Exception exception)
        {
            work.Rollback();
            // Do not forward SQL, parameter values, exception messages or configuration.
            Console.Error.WriteLine("M02 {0} {1} {2} {3}", context.TraceIdentifier, action,
                exception.GetType().Name, (exception as MySqlException)?.Number);
            throw ResultOutput.Exception("操作未完成，请按追踪号核查后重试", "M02.Storage");
        }
    }

    [HttpGet] public Task<DesignScope> ScopeAsync() =>
        Run("scope",null,(store,actions) => store.Scope(actions));
    [HttpPost] public Task<DesignPage> ListAsync([FromBody] DesignSearch input) =>
        Run("list",input.ExpectedOrgId,(s,_) => s.List(input));
    [HttpPost] public Task<DesignDetails> DetailAsync([FromBody] DesignQuery input) =>
        Run("detail",input.ExpectedOrgId,(s,_) => s.Detail(input));
    [HttpPost] public Task<TrialResult> TrialAsync([FromBody] DesignTrial input) =>
        Run("trial",input.ExpectedOrgId,(s,_) => s.Trial(input));
    [HttpPost] public Task<DesignReceipt> EditAsync([FromBody] DesignEdit input) =>
        Run("edit",input.ExpectedOrgId,(s,_) => s.Edit(Key(),input));
    [HttpPost] public Task<DesignReceipt> ReviewAsync([FromBody] DesignReview input) =>
        Run("review",input.ExpectedOrgId,(s,_) => s.Review(Key(),input));
    [HttpPost] public Task<DesignReceipt> AuthorizeAsync([FromBody] DesignAuthorization input) =>
        Run("authorize",input.ExpectedOrgId,(s,_) => s.Authorize(Key(),input));
    [HttpPost] public Task<DesignInvitation[]> InboxAsync([FromBody] DesignInbox input) =>
        Run("inbox",input.ExpectedOrgId,(s,actions) => s.Inbox(actions));
    [HttpPost] public Task<PreviewPage> PreviewAsync([FromBody] DesignPreview input) =>
        Run("preview",input.ExpectedOrgId,(s,actions) => s.Preview(input,actions));
}
