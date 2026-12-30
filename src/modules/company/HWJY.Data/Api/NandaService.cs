using HWJY.Collector.Core;
using FluentValidation;
using HWJY.Collector.Local;
using HWJY.Data.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ZhonTai.Admin.Core.Auth;
using ZhonTai.Admin.Core.Consts;
using ZhonTai.Admin.Core.Dto;
using ZhonTai.Admin.Domain.Role;
using ZhonTai.Admin.Services;
using ZhonTai.Admin.Services.User;
using ZhonTai.DynamicApi;
using ZhonTai.DynamicApi.Attributes;

namespace HWJY.Data;

public static class LocalRegistration
{
    public static void AddLocalCollection(this IServiceCollection services, ICollectionRuntime target)
    {
        services.AddSingleton<ICollectionRuntime>(target);
        if(!target.Local) services.Configure<MvcOptions>(o=>o.Conventions.Add(new ManagedActions()));
        services.AddSingleton<LocalData>();
        services.AddScoped(sp =>
        {
            var user = sp.GetRequiredService<IUser>();
            return new Actor(user.Id, user.TenantId ?? 0, target.Settings.Org);
        });
        services.AddScoped<IProductTrace, Queries>();
        services.AddScoped<ITestMapping, MappingService>();
        services.AddScoped<IValidator<ChangeInput>, ChangeValidator>();
    }
}
internal sealed class ManagedActions : Microsoft.AspNetCore.Mvc.ApplicationModels.IApplicationModelConvention
{
    public void Apply(Microsoft.AspNetCore.Mvc.ApplicationModels.ApplicationModel model)
    {
        foreach(var controller in model.Controllers.Where(c=>c.ControllerType.AsType()==typeof(NandaService)))
        foreach(var action in controller.Actions.ToArray())
            if(action.ActionMethod.Name is not ("CatalogAsync" or "BoardAsync" or "BrowseAsync" or "ExportAsync" or
                "ConfigureAsync" or "DispatchAsync" or "MaintainAsync" or "ApproveAsync" or "HandleAsync" or "ReviewAsync" or
                "ReplayAsync" or "PreviewAsync" or "RebuildAsync" or "ChainAsync" or "BackfillAsync"))
                controller.Actions.Remove(action);
    }
}
public sealed class ChangeValidator : AbstractValidator<ChangeInput>
{
    public ChangeValidator()
    {
        RuleFor(x => x.Action).Must(x => x is "bind" or "unbind");
        RuleFor(x => x.Code).NotEmpty().Matches("^[A-Z0-9_-]{1,48}$");
        RuleFor(x => x.Basis).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.ProductKey).NotEmpty().MaximumLength(256);
        RuleFor(x => x.ActivityKey).NotEmpty().MaximumLength(256);
    }
}

/// <summary>南大采集及来源追溯（仅隔离联验环境）</summary>
[DynamicApi(Area = AdminConsts.AreaName)]
public partial class NandaService(LocalData data, IHostEnvironment environment, IHttpContextAccessor http, IUserService users,
    IProductTrace trace, ITestMapping mapping, IValidator<ChangeInput> validator) : BaseService, IDynamicApi
{
    private async Task<T> Request<T>(Func<Queries, Actor, T> execute)
    {
        var context = http.HttpContext!;
        context.Response.Headers["X-Trace-Id"]=context.TraceIdentifier;
        context.Response.Headers.CacheControl = "no-store, private";
        if (data.Runtime.Local && (!environment.IsDevelopment() || Environment.GetEnvironmentVariable("HWJY_G1_LOCAL") is not ("demo" or "lab"))
            || User.Id <= 0 || (User.TenantId ?? 0) != 0)
            throw ResultOutput.Exception("当前环境或主体未获授权", "G1.Disabled", 403);
        var scope = await users.GetDataPermissionAsync(context.Request.Path.Value);
        if (scope == null || scope.OrgId != data.Settings.Org || scope.DataScope != DataScope.Dept || scope.OrgIds?.Contains(scope.OrgId) != true)
            throw ResultOutput.Exception("无本组织数据权限", "G1.Scope", 403);
        context.Items["P0.AuthorizedOrg"] = scope.OrgId;
        var actor = new Actor(User.Id, User.TenantId ?? 0, scope.OrgId);
        try { return execute(new Queries(data, actor), actor); }
        catch (UnauthorizedAccessException) { throw ResultOutput.Exception("无来源或操作权限", "G1.Scope", 403); }
        catch (ArgumentException) { throw ResultOutput.Exception("请核对参数、分页和请求标识", "G1.Input"); }
        catch (InvalidOperationException ex) when (ex.Message == "G1.Pair")
        { throw ResultOutput.Exception("存在其他有效映射，请先核对并完整解除原关系", "G1.Pair"); }
        catch (InvalidOperationException ex) when (ex.Message == "G1.Missing") { throw ResultOutput.Exception("记录不可用", "G1.Missing"); }
        catch (InvalidOperationException ex) when (ex.Message is "G1.Stale" or "G1.Overlap" or "G1.Conflict" or "G1.Dictionary")
        { throw ResultOutput.Exception("版本或核查状态已变化，请核对后刷新", ex.Message); }
        catch (Exception ex) when (ex.GetBaseException() is MySqlConnector.MySqlException { Number: 1062 })
        { throw ResultOutput.Exception("记录或请求标识冲突", "G1.Conflict"); }
        catch (InvalidDataException ex) when (ex.Message is "G1.StreamRequired" or "G1.Budget")
        { throw ResultOutput.Exception("数据超过当前操作的处理预算，请使用分批查询","G1.Budget"); }
        catch (InvalidOperationException ex) when (ex.Message=="G1.Budget")
        { throw ResultOutput.Exception("超过授权容量，请缩小查询范围","G1.Budget"); }
        catch (Exception) { throw ResultOutput.Exception("本机数据核验失败，请按追踪号检查服务", "G1.Unavailable"); }
    }

    private Guid Key() => Guid.TryParse(http.HttpContext!.Request.Headers["Idempotency-Key"], out var key) && key != Guid.Empty
        ? key : throw new ArgumentException("G1.Input");

    [HttpGet]
    public Task<Page<RunInfo>> RunsAsync(string source, int page = 1, int size = 20)
        => Request((q, _) => q.Runs(source, page, size));
    [HttpGet]
    public Task<RunDetails> RunAsync(string source, string id) => Request((q, _) => q.Run(source, id));
    [HttpGet]
    public Task<Page<ProductRow>> ProductsAsync(string source, string? keyword = null, string? category = null, bool? mapped = null,
        string? round = null, int page = 1, int size = 20) => Request((q, _) => q.Products(source, keyword, category, mapped, round, page, size));
    [HttpGet]
    public Task<ProductDetails> ProductAsync(string source, string id, string? round = null) => Request((q, _) => q.Product(source, id, round));
    [HttpGet]
    public Task<Page<UnifiedRow>> UnifiedAsync(int page = 1, int size = 20) => Request((q, _) => q.Unified(page, size));
    [HttpGet]
    public Task<UnifiedDetails> DetailAsync(string id, int page = 1, int size = 20) => Request((_, _) => trace.Detail(id, page, size));
    [HttpPost]
    public Task<TracePage> TraceAsync([FromBody] TraceFilter input)
        => Request((_, _) => trace.Trace(input ?? throw new ArgumentException("G1.Input")));
    [HttpGet]
    public Task<Page<Issue>> IssuesAsync(string source, string? version = null, int page = 1, int size = 20)
        => Request((q, _) => q.Issues(source, version, page, size));
    [HttpGet]
    public Task<Issue> IssueAsync(string source, string id) => Request((q, _) => q.Issue(source, id));
    [HttpGet]
    public Task<List<FieldValue>> RawAsync(string source, string version, string observation) => Request((q, _) => q.Raw(source, version, observation));

    [HttpPost]
    public Task<Revision> ChangeAsync([FromBody] ChangeInput input) => Request((_, _) =>
        input != null && validator.Validate(input).IsValid ? mapping.Change(input, Key()) : throw new ArgumentException("G1.Input"));
    [HttpPost]
    public Task<string> ResolveAsync([FromBody] AuditInput input) => Request((_, actor) =>
        input != null ? new MappingService(data, actor).Resolve(input, Key(), false) : throw new ArgumentException("G1.Input"));
}
