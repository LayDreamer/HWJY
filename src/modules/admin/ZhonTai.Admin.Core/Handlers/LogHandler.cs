using DotNetCore.CAP;
using Mapster;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Diagnostics;
using ZhonTai.Admin.Core.Middlewares;
using ZhonTai.Admin.Core.Auth;
using ZhonTai.Admin.Core.Configs;
using ZhonTai.Admin.Core.Consts;
using ZhonTai.Admin.Core.Dto;
using ZhonTai.Admin.Core.Exceptions;
using ZhonTai.Admin.Core.GrpcServices;
using ZhonTai.Admin.Core.GrpcServices.Dtos;
using ZhonTai.Admin.Core.Helpers;
using ZhonTai.Admin.Services.Api.Dto;
using ZhonTai.Common.Helpers;

namespace ZhonTai.Admin.Core.Handlers;

/// <summary>Keep status, actor and timing, including on exceptions. Never persist request or response payloads.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class OperationMetadataOnlyAttribute : Attribute { }

/// <summary>
/// 操作日志处理
/// </summary>
public class LogHandler : ILogHandler
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger _logger;
    private readonly IOptions<AppConfig> _appConfig;
    private readonly IOprationLogGrpcService _oprationLogGrpcService;
    private readonly IUser _user;
    private readonly ApiHelper _apiHelper;

    public LogHandler(
        IHttpContextAccessor httpContextAccessor,
        ILogger<LogHandler> logger,
        IOptions<AppConfig> appConfig,
        IOprationLogGrpcService oprationLogGrpcService,
        IUser user,
        ApiHelper apiHelper
    )
    {
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
        _appConfig = appConfig;
        _oprationLogGrpcService = oprationLogGrpcService;
        _user = user;
        _apiHelper = apiHelper;
    }

    public async Task LogAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var descriptor = context.ActionDescriptor;
        var metadataOnly = descriptor.EndpointMetadata?.OfType<OperationMetadataOnlyAttribute>().Any() == true
            || context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<OperationMetadataOnlyAttribute>() != null
            || descriptor is ControllerActionDescriptor controller &&
                (controller.ControllerTypeInfo?.IsDefined(typeof(OperationMetadataOnlyAttribute), true) == true
                 || controller.MethodInfo?.IsDefined(typeof(OperationMetadataOnlyAttribute), true) == true);
        var stopwatch = Stopwatch.StartNew();
        ActionExecutedContext completed;
        try { completed = await next(); }
        catch (Exception error)
        {
            await WriteAsync(context.HttpContext, context.ActionDescriptor.AttributeRouteInfo?.Template,
                stopwatch.ElapsedMilliseconds, error, context.ActionArguments, null, metadataOnly);
            throw;
        }
        await WriteAsync(context.HttpContext, context.ActionDescriptor.AttributeRouteInfo?.Template,
            stopwatch.ElapsedMilliseconds, completed.Exception, context.ActionArguments, completed.Result, metadataOnly);
    }

    internal static readonly object Recorded = new();

    public Task LogRejectedAsync(HttpContext http, string route, long elapsed) =>
        WriteAsync(http, route, elapsed, null, null, null, true);

    private async Task WriteAsync(HttpContext http, string route, long elapsed, Exception error,
        IDictionary<string, object> arguments, IActionResult result, bool metadataOnly)
    {
        try
        {
            if (string.IsNullOrEmpty(route) || http.Items.ContainsKey(Recorded)) return;
            var path = route.Trim('/').ToLowerInvariant();
            var api = (await _apiHelper.GetApiListAsync()).FirstOrDefault(a => a.Path == path);
            if (api?.EnabledLog == true)
            {
                http.Items[Recorded] = true;
                var json = result as JsonResult;
                var envelope = json?.Value as IResultOutput;
                var app = error as AppException;
                var status = app?.StatusCode ?? (error != null ? ExceptionMiddleware.ErrorStatus(error) :
                    json?.StatusCode ?? (result as StatusCodeResult)?.StatusCode ?? (result as ObjectResult)?.StatusCode ?? http.Response.StatusCode);
                var ok = error == null && status < 400 && envelope?.Success != false;
                var code = app?.AppCode ?? envelope?.Code;
                if (string.IsNullOrEmpty(code) || code.Length > 64 || !code.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'))
                    code = ok ? "P0.Ok" : status switch
                    {
                        401 => P0ErrorCodes.Unauthorized, 403 => P0ErrorCodes.Forbidden,
                        409 => P0ErrorCodes.Conflict, 500 => P0ErrorCodes.Unexpected, _ => P0ErrorCodes.Business
                    };
                var org = http.Items.TryGetValue("P0.AuthorizedOrg", out var id) && id is long value
                    ? value : _user.DataPermission?.OrgId;
                var trace = P0RequestContextMiddleware.GetTraceId(http);
                var input = new OperationLogAddInput
                {
                    Status = ok, ApiMethod = http.Request.Method.ToLowerInvariant(), ApiPath = path,
                    ApiLabel = api.Label, ElapsedMilliseconds = elapsed, StatusCode = status,
                    Msg = $"trace={trace} code={code} subject={_user.TenantId ?? 0} org={org?.ToString() ?? "unknown"}",
                    IP = IPHelper.GetIP(_httpContextAccessor?.HttpContext?.Request)
                };
                // Rejections and metadata-only actions never serialize either side of the request.
                // Also protect the catalog route when MVC supplies incomplete descriptors.
                if (ok && !metadataOnly &&
                    !path.StartsWith("api/admin/catalog/", StringComparison.Ordinal) &&
                    !path.StartsWith("api/admin/nanda/", StringComparison.Ordinal))
                {
                    if (api.EnabledParams && arguments?.Count > 0)
                        input.Params = JsonHelper.Serialize(arguments);
                    if (api.EnabledResult && json != null)
                        input.Result = JsonHelper.Serialize(json.Value);
                }

                input.Name = _user.Name;
                input.CreatedUserId = _user.Id;
                input.CreatedUserName = _user.UserName;
                input.CreatedUserRealName = _user.Name;
                input.TenantId = _user.TenantId;

                if(_appConfig.Value.Log.Method == LogMethod.Cap)
                {
                    await AppInfo.GetRequiredService<ICapPublisher>().PublishAsync(SubscribeNames.OperationLogAdd, input);
                }
                else
                {
                    await _oprationLogGrpcService.AddAsync(input.Adapt<OperationLogAddGrpcInput>());
                }
            }
        }
        catch (Exception ex)
        {
            // The diagnostic provider may share a failing sink. Do not mask the action or retry it.
            try { _logger.LogError("操作日志写入失败 {FailureType} {TraceId}", ex.GetType().Name, P0RequestContextMiddleware.GetTraceId(http)); }
            catch { /* best effort only */ }
        }
    }
}
