using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using System.Net;
using ZhonTai.Admin.Core.Exceptions;
using ZhonTai.Admin.Core.Dto;
using ZhonTai.Common.Helpers;
using MySqlConnector;

namespace ZhonTai.Admin.Core.Middlewares;

/// <summary>
/// 异常中间件
/// </summary>
public class ExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger _logger;

    public ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext httpContext)
    {
        try
        {
            await _next(httpContext);
        }
        catch (AppException ex)
        {
            await HandleAppExceptionAsync(httpContext, ex);
        }
        catch (Exception ex)
        {
            await HandleExceptionAsync(httpContext, ex);
        }
    }

    private static Task HandleAppExceptionAsync(HttpContext context, AppException appException)
    {
        context.Response.ContentType = "application/json";
        context.Response.StatusCode = appException.StatusCode;

        return context.Response.WriteAsync(JsonHelper.Serialize(new ResultOutput<string>()
        {
            Code = appException.AppCode.NotNull() ? appException.AppCode : P0ErrorCodes.Business,
            TraceId = P0RequestContextMiddleware.GetTraceId(context)
        }.NotOk(appException.AppMessage)));
    }

    private Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        context.Response.ContentType = "application/json";
        context.Response.StatusCode = ErrorStatus(exception);
        var isUniqueConstraint = context.Response.StatusCode == 409;
        // Preserve failure class and correlation without serializing messages, inner errors, SQL or headers.
        var trace = P0RequestContextMiddleware.GetTraceId(context);
        Exception safeError = exception is InvalidOperationException && !isUniqueConstraint
            ? new InvalidOperationException(P0ErrorCodes.Unexpected)
            : new Exception(isUniqueConstraint ? P0ErrorCodes.Conflict : P0ErrorCodes.Unexpected);
        _logger.LogError(safeError,
            "Request failed {FailureType} {TraceId} {StatusCode}", exception.GetType().Name, trace, context.Response.StatusCode);

        return context.Response.WriteAsync(JsonHelper.Serialize(new ResultOutput<string>
        {
            Code = isUniqueConstraint ? P0ErrorCodes.Conflict : P0ErrorCodes.Unexpected,
            TraceId = P0RequestContextMiddleware.GetTraceId(context)
        }.NotOk(isUniqueConstraint ? "The requested resource conflicts with existing data." : "An unexpected server error occurred.")));
    }

    internal static int ErrorStatus(Exception exception) =>
        FindMySqlException(exception)?.Number == 1062 ? (int)HttpStatusCode.Conflict : (int)HttpStatusCode.InternalServerError;

    private static MySqlException? FindMySqlException(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is MySqlException mysqlException)
            {
                return mysqlException;
            }
        }

        return null;
    }
}
