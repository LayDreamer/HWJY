using System;
using System.Collections.Generic;
using System.Linq;
using Hwjy.Public;
using Hwjy.Public.Contracts;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;
using ZhonTai.Admin.Core.Handlers;
using ZhonTai.Admin.Core.Middlewares;

internal sealed class CatalogOpenApi : IOperationFilter, ISchemaFilter
{
    private const string IdPattern = "^[1-9][0-9]{0,18}$";

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (context.MethodInfo.DeclaringType != typeof(CatalogService)) return;
        var action = context.ApiDescription.RelativePath.Split('/').Last().ToLowerInvariant();
        // Use the exact scheme ID registered by Admin.Core for the local JWT UI.
        operation.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = [] }];
        var errors = action switch
        {
            "scope" => "读取当前主组织，保留 orgId 原始字符串。",
            "page" or "options" => "Pub.Kind 类型错误，Pub.Query 分页或筛选越界。page 1–100000，size 1–100，keyword 最长 60。" +
                (action == "options" ? "仅返回启用且关联单位可用的档案。" : "含已停用档案。"),
            "detail" => "Pub.Kind 类型错误，Pub.Id 标识错误，Pub.Missing 不可见。",
            _ => "Pub.Request 请求键或版本无效，Pub.Kind 类型错误，Pub.Id 标识错误，Pub.Conflict 同键异内容或异组织，" +
                 "Pub.Missing 回执对象不可见，" +
                 (action != "create" ? "Pub.Stale 版本或状态变化，" : "") + "Pub.Unit 关联单位无效。" +
                 (action is "create" or "edit" ? "Pub.Input 内容错误，Pub.Duplicate 编码重复，P0.Validation 校验失败。" : "") +
                 (action == "disable" ? "Pub.InUse 单位仍在使用。" : "")
        };
        operation.Description = $"PUB-01-R1 · 需 api:admin:catalog:{action} 及同角色当前组织范围。{errors}" +
            (context.ApiDescription.HttpMethod == "POST" ? "必填 Idempotency-Key，非全零 UUID。超时仅原组织原内容同键重试。" : "") +
            "同时检查 HTTP 状态和 success。401 P0.Unauthorized，403 P0.Forbidden 或 Pub.Scope。失败保留 traceId，与响应头 X-Trace-Id 对照。";
        foreach (var parameter in operation.Parameters?.OfType<OpenApiParameter>() ?? [])
        {
            if (parameter.Schema is not OpenApiSchema schema) continue;
            parameter.Required = parameter.Name is "kind" or "id" or "revision" or "expectedOrgId" or "Idempotency-Key";
            if (parameter.Required) schema.Type &= ~JsonSchemaType.Null;
            switch (parameter.Name)
            {
                case "expectedOrgId":
                    parameter.Description = "打开页面时 scope.orgId 的原始值，单值必填。仅作一致性校验。变化后拒绝旧请求并清空页面。";
                    schema.Pattern = IdPattern;
                    break;
                case "kind": schema.Enum = ["unit", "product"]; break;
                case "id": schema.Pattern = IdPattern; break;
                case "revision": schema.Minimum = "1"; schema.Maximum = "2147483646"; break;
                case "page": schema.Minimum = "1"; schema.Maximum = "100000"; break;
                case "size": schema.Minimum = "1"; schema.Maximum = "100"; break;
                case "keyword": schema.MaxLength = 60; break;
                case "Idempotency-Key":
                    parameter.Description = "非全零 UUID（D 格式），每个新命令一个。未知结果仅在原组织按原操作、原内容、原键重试。";
                    schema.Format = "uuid";
                    schema.Pattern = "^(?!00000000-0000-0000-0000-000000000000$)[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}$";
                    break;
            }
        }
        if (operation.RequestBody is OpenApiRequestBody body) body.Required = true;
        var error = context.SchemaGenerator.GenerateSchema(typeof(ResponseStatusData), context.SchemaRepository);
        OpenApiResponse Failure(string message) => new()
        {
            Description = message + "。success=false，含 code、msg、traceId。",
            Content = new Dictionary<string, OpenApiMediaType> { ["application/json"] = new() { Schema = error } }
        };
        operation.Responses["401"] = Failure("P0.Unauthorized 未认证或登录过期");
        operation.Responses["403"] = Failure("P0.Forbidden 功能拒绝或 Pub.Scope 授权失效、组织条件不符");
        operation.Responses["500"] = Failure("P0.Unexpected 服务异常");
        if (operation.Responses["200"] is OpenApiResponse success)
            success.Description = "成功或业务拒绝。success=false 时检查 code 和 traceId。" + errors;
        foreach (var response in operation.Responses.Values.OfType<OpenApiResponse>())
        {
            response.Headers ??= new Dictionary<string, IOpenApiHeader>();
            response.Headers[P0RequestContextMiddleware.TraceIdHeader] = new OpenApiHeader
            {
                Description = "本次请求追踪号，与错误正文 traceId 相同。",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String, MaxLength = 128 }
            };
        }
    }

    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema is not OpenApiSchema model || model.Properties == null) return;
        if (context.Type == typeof(CatalogEdit))
        {
            model.Description = "单位 spec 为空字符串、unitId 为空。商品须有规格和当前组织启用的单位。";
            model.Required = new HashSet<string> { "code", "name" };
            model.Properties["code"] = new OpenApiSchema { Type = JsonSchemaType.String, Pattern = "^[A-Z0-9_-]{1,32}$" };
            model.Properties["name"] = new OpenApiSchema { Type = JsonSchemaType.String, MinLength = 1, MaxLength = 60 };
            model.Properties["spec"] = new OpenApiSchema { Type = JsonSchemaType.String, MaxLength = 60 };
            model.Properties["unitId"] = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null, Pattern = IdPattern };
        }
        if (context.Type == typeof(CatalogOrganization) || context.Type == typeof(CatalogPage) || context.Type == typeof(CatalogRow))
        {
            model.Required = model.Properties.Keys.ToHashSet();
            foreach (var (name, field) in model.Properties)
                if (name is not ("unitId" or "unitName") && field is OpenApiSchema property)
                    property.Type &= ~JsonSchemaType.Null;
        }
    }
}
