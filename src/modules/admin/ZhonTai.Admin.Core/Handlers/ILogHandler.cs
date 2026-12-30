using Microsoft.AspNetCore.Mvc.Filters;

namespace ZhonTai.Admin.Core.Handlers;

/// <summary>
/// 操作日志处理接口
/// </summary>
public interface ILogHandler
{
    /// <summary>
    /// 写操作日志
    /// </summary>
    /// <param name="context"></param>
    /// <param name="next"></param>
    /// <returns></returns>
    Task LogAsync(ActionExecutingContext context, ActionExecutionDelegate next);

    /// <summary>授权先于 MVC 过滤器拒绝时，仅记录操作元数据。</summary>
    Task LogRejectedAsync(Microsoft.AspNetCore.Http.HttpContext http, string route, long elapsed) => Task.CompletedTask;
}