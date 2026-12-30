using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;
using ZhonTai.Admin.Core.Handlers;
using ZhonTai.Admin.Core.Middlewares;

namespace HWJY.Marketing.CampaignDesign;

public static partial class DesignLab
{
    public static void AddOpenApi(IServiceCollection services) =>
        services.Configure<SwaggerGenOptions>(options => options.OperationFilter<CampaignOpenApi>());
}

internal sealed class CampaignOpenApi : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (context.MethodInfo.DeclaringType != typeof(CampaignDesignService)) return;
        var action = context.ApiDescription.RelativePath!.Split('/').Last().ToLowerInvariant();
        var permission = "api:admin:campaign-design:" + action;
        operation.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer",context.Document)] = [] }];
        operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
        operation.Extensions["x-permission"] = new JsonNodeExtension(JsonValue.Create(permission));
        var errors = "P0.Validation 类型或格式错误，M02.Invalid 配置或命令不合法，M02.Stale 版本冲突，M02.Storage 存储失败。";
        if (action == "preview") errors += "M02.Expired 授权或版本失效。";
        if (action is "edit" or "review" or "authorize")
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                In = ParameterLocation.Header, Name = "Idempotency-Key", Required = true,
                Description = "非零 UUID，重试保持原组织、操作、请求正文和请求键。",
                Schema = new OpenApiSchema
                {
                    Type = JsonSchemaType.String, Format = "uuid",
                    Pattern = "^(?!00000000-0000-0000-0000-000000000000$)[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}$"
                }
            });
            errors += "M02.Key 请求键缺失或无效，M02.Conflict 同键异内容。";
        }
        operation.Description = $"仅限本机合成演练。要求 {permission} 及当前主组织范围。检查 HTTP 状态和 success。失败保留 code、msg、traceId。{errors}";
        if (operation.RequestBody is OpenApiRequestBody body) body.Required = true;
        var error = context.SchemaGenerator.GenerateSchema(typeof(ResponseStatusData), context.SchemaRepository);
        OpenApiResponse Failure(string reason) => new()
        {
            Description = reason + "。success=false，含 code、msg、traceId。",
            Content = new Dictionary<string, OpenApiMediaType> { ["application/json"] = new() { Schema = error } }
        };
        operation.Responses ??= new OpenApiResponses();
        operation.Responses["401"] = Failure("P0.Unauthorized 登录过期或未认证");
        operation.Responses["403"] = Failure("P0.Forbidden 功能被拒绝或 M02.Scope 授权或组织范围已变化");
        operation.Responses["500"] = Failure("P0.Unexpected 服务异常");
        if (operation.Responses["200"] is OpenApiResponse ok)
            ok.Description = "成功或业务拒绝。success=false 时使用 code 和 traceId。" + errors;
        foreach (var response in operation.Responses.Values.OfType<OpenApiResponse>())
        {
            response.Headers ??= new Dictionary<string, IOpenApiHeader>();
            response.Headers[P0RequestContextMiddleware.TraceIdHeader] = new OpenApiHeader
            {
                Description = "请求追踪号，与错误正文 traceId 一致。",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String, MaxLength = 128 }
            };
        }
    }
}
