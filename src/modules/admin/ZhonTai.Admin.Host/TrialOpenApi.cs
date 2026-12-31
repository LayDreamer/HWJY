using System.Collections.Generic;
using System.Linq;
using HWJY.Marketing.CodeTrace;
using HWJY.Marketing.Stocktake;
using HWJY.Data.UnitReview;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;
using ZhonTai.Admin.Core.Handlers;
using ZhonTai.Admin.Core.Middlewares;

internal sealed class TrialOpenApi : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var owner = context.MethodInfo.DeclaringType;
        var prefix = owner == typeof(CodeTraceService) ? "CT" : owner == typeof(UnitReviewService) ? "A04" :
            owner == typeof(IntegrationService) || owner == typeof(ChannelService) || owner == typeof(StocktakeService) ? "ST" : null;
        if (prefix == null) return;
        var action = context.ApiDescription.RelativePath.Split('/').Last().ToLowerInvariant();
        if (action is "execute" or "import" or "propose" or "review" or "queue" or "replay" or "adopt"
            or "save" or "move" or "note" or "create" or "report" or "precheck")
        {
            operation.Parameters ??= [];
            var key = operation.Parameters.OfType<OpenApiParameter>().FirstOrDefault(p => p.Name == "Idempotency-Key");
            if (key == null)
            {
                key = new OpenApiParameter { Name = "Idempotency-Key", In = ParameterLocation.Header };
                operation.Parameters.Add(key);
            }
            key.Required = true;
            key.Description = "非零 UUID。超时仅在同一身份、组织和登录批次按原内容重试。";
            key.Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid",
                Pattern = "^(?!00000000-0000-0000-0000-000000000000$)[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}$" };
        }
        var schema = context.SchemaGenerator.GenerateSchema(typeof(ResponseStatusData), context.SchemaRepository);
        void Error(string http, string codes) => operation.Responses[http] = new OpenApiResponse
        {
            Description = codes + "，失败时检查 success、code、msg、traceId。",
            Content = new Dictionary<string, OpenApiMediaType> { ["application/json"] = new() { Schema = schema } }
        };
        Error("400", "P0.Validation / " + (prefix == "ST" ? "ST.Key" : prefix + ".Input"));
        Error("401", "P0.Unauthorized");
        Error("403", "P0.Forbidden / " + prefix + ".Scope");
        if (owner == typeof(IntegrationService))
        {
            Error("403", "P0.Forbidden / ST.Denied");
            Error("503", "ST.Unavailable");
            operation.Description = "部门内按组织、主体、身份及操作实时授权。会员或运营查询每页 50 项，页码 1–1000。";
        }
        if (prefix != "CT") Error("404", prefix + ".Missing");
        Error("409", prefix + ".Stale / " + prefix + ".Conflict" +
            (prefix == "ST" ? " / ST.Busy / ST.Duplicate / ST.Frozen / ST.Repeat / ST.Authority" : prefix == "CT" ? " / CT.Duplicate" : ""));
        Error("500", prefix == "ST" ? "P0.Unexpected / ST.Unavailable" : "P0.Unexpected");
        if (prefix != "ST") Error("503", prefix + ".Unavailable");
        else if (action is "review" or "precheck")
            Error("503", "ST.Upstream");
        if (operation.Responses["200"] is OpenApiResponse ok)
            ok.Description = "成功或业务拒绝，检查 success、code 和 traceId。";
        foreach (var response in operation.Responses.Values.OfType<OpenApiResponse>())
        {
            response.Headers ??= new Dictionary<string, IOpenApiHeader>();
            response.Headers[P0RequestContextMiddleware.TraceIdHeader] = new OpenApiHeader
            { Description = "错误正文 traceId 对应的跟踪号", Schema = new OpenApiSchema { Type = JsonSchemaType.String } };
        }
    }
}
