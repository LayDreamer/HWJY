using HWJY.Marketing.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ZhonTai.Admin.Core.Consts;
using ZhonTai.Admin.Core.Dto;
using ZhonTai.Admin.Services;
using ZhonTai.DynamicApi;
using ZhonTai.DynamicApi.Attributes;

namespace HWJY.Marketing.CodeTrace;

/// <summary>双码追溯和异常核查，仅隔离候选环境。</summary>
[DynamicApi(Area = AdminConsts.AreaName)]
public class CodeTraceService(IHttpContextAccessor http) : BaseService, IDynamicApi
{
    private async Task<T> Run<T>(Func<TraceOperations,Task<T>> operation)
    {
        var c=http.HttpContext!;
        c.Response.Headers.CacheControl="private, no-store";
        c.Response.Headers["X-Trace-Id"]=c.TraceIdentifier;
        if(c.Request.QueryString.HasValue || c.Request.ContentLength > 16384)
            throw ResultOutput.Exception("请通过请求正文提交，大小限 16 KB","CT.Input");
        try { return await operation(c.RequestServices.GetRequiredService<TraceOperations>()); }
        catch(TraceFault e)
        {
            throw ResultOutput.Exception(e.Message,e.Code,e.Code switch {
                "CT.Scope" or "CT.SelfReview" or "CT.Scene"=>403,
                "CT.Stale" or "CT.Conflict" or "CT.Duplicate"=>409,_=>400 });
        }
        catch(Exception error)
        {
            var cause=error.GetBaseException();
            c.RequestServices.GetRequiredService<ILogger<CodeTraceService>>().LogWarning(
                "Trace request failed {Failure} {Number} {Method} {TraceId}",cause.GetType().Name,
                (cause as MySqlConnector.MySqlException)?.Number ?? 0,cause.TargetSite?.Name,c.TraceIdentifier);
            throw ResultOutput.Exception("暂时无法核验，请保留请求标识并按追踪号检查","CT.Unavailable",503);
        }
    }
    private static T Required<T>(T? value) where T:class => value ?? throw new TraceFault("CT.Input","请求正文不能为空");

    [HttpPost] public Task<TraceScope> ScopeAsync()=>Run(op=>op.Scope());
    [HttpPost] public Task<TraceResult> ResolveAsync([FromBody] TraceInput input)=>Run(op=>op.Query(Required(input)));
    [HttpPost] public Task<Identification> IdentifyAsync([FromBody] SceneInput input)=>Run(op=>op.IdentifyAsync(Required(input)));
    [HttpPost] public Task<CasePage> ListAsync([FromBody] CaseFilter input)=>Run(op=>op.List(Required(input)));
    [HttpPost] public Task<CaseDetail> DetailAsync([FromBody] DetailInput input)=>Run(op=>op.Detail(Required(input)));
    [HttpPost] public Task<CaseDetail> ExecuteAsync([FromBody] CaseCommand input,
        [FromHeader(Name="Idempotency-Key")] string key)=>Run(op=>op.Execute(Required(input),
            Guid.TryParseExact(key,"D",out var id)?id:Guid.Empty));
}
