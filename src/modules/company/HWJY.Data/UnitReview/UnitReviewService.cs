using System.Data;
using HWJY.Data.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.Extensions.Hosting;
using MySqlConnector;
using Microsoft.Extensions.Logging;
using ZhonTai.Admin.Core.Consts;
using ZhonTai.Admin.Core.Db.Transaction;
using ZhonTai.Admin.Core.Dto;
using ZhonTai.Admin.Domain.Role;
using ZhonTai.Admin.Services;
using ZhonTai.Admin.Services.User;
using ZhonTai.DynamicApi;
using ZhonTai.DynamicApi.Attributes;

namespace HWJY.Data.UnitReview;

// Same assembly as G1. Adding either feature must not expose the other's endpoints.
public sealed class ReviewEndpoints(bool lab) : IApplicationModelConvention
{
    public void Apply(ApplicationModel model)
    {
        foreach (var c in model.Controllers.Where(c => c.ControllerType.Assembly == typeof(UnitReviewService).Assembly).ToArray())
            if ((c.ControllerType.AsType() == typeof(UnitReviewService)) != lab) model.Controllers.Remove(c);
    }
}

/// <summary>规格及历史单位核查（本机合成数据）</summary>
[DynamicApi(Area = AdminConsts.AreaName)]
public class UnitReviewService(UnitOfWorkManagerCloud manager, IUserService users, IHttpContextAccessor http,
    IHostEnvironment environment, ILogger<UnitReviewService> logger) : BaseService, IDynamicApi, IUnitReviewLookup
{
    private async Task<T> Access<T>(string action, string? expectedOrg, bool write,
        Func<ReviewStore, ReviewScope, Guid, T> run)
    {
        var ctx = http.HttpContext!;
        ctx.Response.Headers.CacheControl = "no-store, private";
        ctx.Response.Headers["X-Trace-Id"] = ctx.TraceIdentifier;
        if (!environment.IsDevelopment() || Environment.GetEnvironmentVariable("HWJY_A04_LOCAL") != "lab" ||
            !Guid.TryParse(Environment.GetEnvironmentVariable("HWJY_A04_UUID"), out var server) || server == Guid.Empty ||
            ctx.Connection.RemoteIpAddress is not { } remote || !System.Net.IPAddress.IsLoopback(remote) ||
            User.Id <= 0 || (User.TenantId ?? 0) != 0)
            throw ResultOutput.Exception("核查环境或账号未授权", "A04.Scope", 403);

        var route = "/api/admin/unit-review/" + action;
        var scope = await users.GetDataPermissionAsync(route);
        if (scope == null || scope.OrgId is not (189097691009093L or 726122904000002L) ||
            scope.DataScope != DataScope.Dept || scope.OrgIds?.Contains(scope.OrgId) != true ||
            action != "scope" && expectedOrg != scope.OrgId.ToString())
            throw ResultOutput.Exception("当前组织或数据范围已变化，请重新进入", "A04.Scope", 403);
        long org = scope.OrgId;
        long subject = org == 189097691009093L ? 401 : 402;
        ctx.Items["P0.AuthorizedOrg"] = org;
        Guid key = default;
        if (write && (!Guid.TryParseExact(ctx.Request.Headers["Idempotency-Key"].ToString(), "D", out key) || key == Guid.Empty))
            throw ResultOutput.Exception("请提供有效的幂等请求标识", "A04.Input");
        try
        {
            using var uow = manager.Begin(DbKeys.AdminDb, isolationLevel: IsolationLevel.ReadCommitted);
            try
            {
                var tx = (MySqlTransaction)uow.GetOrBeginTransaction();
                using var db = new Sql(tx.Connection!, tx);
                if (db.Number("""
                    SELECT DATABASE()='hwjy_a04_main' AND @@server_uuid=@p0
                       AND SUBSTRING_INDEX(CURRENT_USER(),'@',1)='hwjy_a04_app'
                    """, server.ToString("D")) != 1) throw new ReviewFault("Scope");
                var store = new ReviewStore(db, User.Id, org, subject);
                var grant = store.Require(action, write);
                var value = run(store, grant, key);
                uow.Commit();
                return value;
            }
            catch { uow.Rollback(); throw; }
        }
        catch (ReviewFault e)
        {
            var (text, status) = e.Message switch
            {
                "Scope" => ("授权范围已变化，请重新进入", 403),
                "Missing" => ("原行、业务时点或版本不匹配", 404),
                "Conflict" => ("请求标识或原行内容冲突", 409),
                "Stale" => ("版本或处理阶段已变化，请刷新原行", 409),
                "Self" => ("请由提报人以外的人员复核", 403),
                "Input" => ("请检查原行、版本、处置选项、换算系数与证据编号", 400),
                _ => ("核查记录暂不可用，请按追踪号复查", 503)
            };
            throw ResultOutput.Exception(text, "A04." + e.Message, status);
        }
        catch (Exception error)
        {
            logger.LogWarning("Unit review failed {Action} {Trace} {Type} {Number}", action, ctx.TraceIdentifier,
                error.GetType().Name, (error.GetBaseException() as MySqlException)?.Number);
            throw ResultOutput.Exception("服务暂不可用，请保留原请求标识重试", "A04.Unavailable", 503);
        }
    }

    [HttpPost]
    public Task<ReviewScope> ScopeAsync() => Access("scope", null, false, (_, grant, _) => grant);

    [HttpPost]
    public Task<ReviewBoard> BoardAsync([FromBody] ReviewFilter input) =>
        Access("board", input?.ExpectedOrgId, false, (s, _, _) => s.Board(input!));

    [HttpPost]
    public Task<ReviewDetail> DetailAsync([FromBody] ReviewKey input) =>
        Access("detail", input?.ExpectedOrgId, false, (s, _, _) => s.Detail(input!));

    [HttpPost]
    public Task<ReviewRow> LookupAsync([FromBody] ReviewLookup input) =>
        Access("lookup", input?.OrgId, false, (s, _, _) => s.Lookup(input!));

    [HttpPost]
    public Task<ReviewReceipt> ImportAsync([FromBody] ReviewImport input) =>
        Access("import", input?.ExpectedOrgId, true, (s, _, key) => s.Execute(key, "import", null));

    private Task<ReviewReceipt> Change(string action, ReviewCommand input) =>
        Access(action, input?.ExpectedOrgId, true, (s, _, key) => s.Execute(key, action, input));

    [HttpPost]
    public Task<ReviewReceipt> ProposeAsync([FromBody] ReviewCommand input) => Change("propose", input);

    [HttpPost]
    public Task<ReviewReceipt> ReviewAsync([FromBody] ReviewCommand input) => Change("review", input);

    [HttpPost]
    public Task<ReviewReceipt> QueueAsync([FromBody] ReviewCommand input) => Change("queue", input);

    [HttpPost]
    public Task<ReviewReceipt> ReplayAsync([FromBody] ReviewCommand input) => Change("replay", input);

    [HttpPost]
    public Task<ReviewReceipt> AdoptAsync([FromBody] ReviewCommand input) => Change("adopt", input);
}
