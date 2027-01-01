using FreeSql;
using System;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using ZhonTai.Admin.Core.Consts;
using ZhonTai.Admin.Core.Db.Transaction;
using Microsoft.AspNetCore.Http;
using ZhonTai.Admin.Core.Auth;
using ZhonTai.Admin.Core.Dto;
using ZhonTai.Admin.Core.Exceptions;
using ZhonTai.Admin.Domain.Permission;
using ZhonTai.Admin.Domain.Role;
using ZhonTai.Admin.Domain.User;

namespace ZhonTai.Admin.Services.User;

/// <summary>单主体候选。保留 Host 的鉴权，并实时核对同一角色上的功能与范围。</summary>
public sealed class CatalogScope(UnitOfWorkManagerCloud manager, IHttpContextAccessor http) : ICatalogScope
{
    public Task<CatalogAccess> ResolveAsync(long actor, long? tenant)
    {
        var context = http.HttpContext ?? throw Denied();
        var unit = manager.GetUnitOfWorkManager(DbKeys.AdminDb);
        // Keep the primary organization stable until the catalog write and its receipt commit together.
        var transaction = HttpMethods.IsPost(context.Request.Method)
            ? unit.Current?.GetOrBeginTransaction() ?? throw Denied()
            : null;
        return ResolveAsync(unit.Orm, actor, tenant, context, transaction);
    }

    private sealed class Grant
    {
        public long Id { get; set; }
        public string Name { get; set; }
        public DataScope DataScope { get; set; }
    }

    private const string Prefix = "/api/admin/catalog/";

    private static AppException Denied() => ResultOutput.Exception("无当前组织的操作权限", "Pub.Scope", 403);

    public static async Task<CatalogAccess> ResolveAsync(IFreeSql db, long actor, long? tenant, HttpContext context,
        DbTransaction transaction = null)
    {
        var request = context.Request;
        var path = request.Path.Value?.TrimEnd('/').ToLowerInvariant();
        if (actor <= 0 || tenant.GetValueOrDefault() != 0 || context.User.Identity?.IsAuthenticated != true ||
            !long.TryParse(context.User.FindFirst(ClaimAttributes.UserId)?.Value, out var caller) || caller != actor ||
            !Enum.TryParse<UserType>(context.User.FindFirst(ClaimAttributes.UserType)?.Value, out var type) ||
            type is not (UserType.DefaultUser or UserType.PlatformAdmin) ||
            path == null || !path.StartsWith(Prefix, StringComparison.Ordinal))
            throw Denied();

        var action = path[Prefix.Length..];
        var method = action switch
        {
            "ndpage" or "scope" or "page" or "options" or "detail" => HttpMethods.Get,
            "ndsubmit" or "ndreview" or "create" or "edit" or "disable" or "enable" => HttpMethods.Post,
            _ => throw Denied()
        };
        if (request.Method != method) throw Denied();

        // 不从缓存取角色或范围，避免旧登录在撤权后继续访问。全部、下级组织均收窄到主组织。
        var code = "api:admin:catalog:" + action;
        // Single-tenant FreeSql mapping ignores the TenantId property. Inspect the
        // physical columns as well, so imported/foreign tenant rows fail closed.
        const string sql = """
            SELECT o.Id, o.Name, r.DataScope
            FROM base_user u
            JOIN base_user_org m ON m.UserId=u.Id AND m.OrgId=u.OrgId
            JOIN base_org o ON o.Id=u.OrgId
            JOIN base_user_role ur ON ur.UserId=u.Id
            JOIN base_role r ON r.Id=ur.RoleId
            JOIN base_role_permission rp ON rp.RoleId=r.Id
            JOIN base_permission p ON p.Id=rp.PermissionId
            JOIN base_permission_api pa ON pa.PermissionId=p.Id
            JOIN base_api a ON a.Id=pa.ApiId
            JOIN base_permission menu ON menu.Id=p.ParentId
            JOIN base_role_permission mg ON mg.PermissionId=menu.Id AND mg.RoleId=r.Id
            WHERE u.Id=@actor AND u.Type=@userType AND u.Status IS NULL AND u.IsDeleted=0 AND u.Enabled=1
              AND coalesce(u.TenantId,0)=0 AND coalesce(o.TenantId,0)=0 AND coalesce(r.TenantId,0)=0
              AND o.Id>0 AND o.IsDeleted=0 AND o.Enabled=1
              AND r.Type=@role AND r.IsDeleted=0
              AND p.Type=@dot AND p.IsDeleted=0 AND p.Enabled=1 AND p.Code=@code
              AND a.IsDeleted=0 AND a.Enabled=1 AND a.Path=@path AND a.HttpMethods=@method
              AND menu.Type=@menuType AND menu.Path=@menuPath AND menu.IsDeleted=0 AND menu.Enabled=1
              AND (r.DataScope IN (@scopeAll,@dept,@children,@self) OR
                (r.DataScope=@custom AND EXISTS (SELECT 1 FROM base_role_org ro WHERE ro.RoleId=r.Id AND ro.OrgId=o.Id)))
            """;
        var grants = await db.Ado.QueryAsync<Grant>(transaction, transaction == null ? sql : sql + " FOR SHARE OF u", new {
                actor, userType = (int)type, role = (int)RoleType.Role, dot = (int)PermissionType.Dot,
                code, path, method, menuPath = action.StartsWith("nd", StringComparison.Ordinal) ? "/platform/nd/products" : "/platform/system/catalog", menuType = (int)PermissionType.Menu, scopeAll = (int)DataScope.All,
                dept = (int)DataScope.Dept, children = (int)DataScope.DeptWithChild,
                self = (int)DataScope.Self, custom = (int)DataScope.Custom
            });
        if (grants.Count == 0 || string.IsNullOrWhiteSpace(grants[0].Name)) throw Denied();
        var org = grants[0];
        // An exact precondition, never a scope selector. Reject missing, padded and repeated parameters.
        var actual = org.Id.ToString(CultureInfo.InvariantCulture);
        bool Matches(string name, bool required) => request.Query.TryGetValue(name, out var values)
            ? values.Count == 1 && values[0] == actual : !required;
        if (!Matches("expectedOrgId", action != "scope") || !Matches("orgId", false)) throw Denied();

        return new CatalogAccess(0, org.Id, org.Name, actor, grants.All(g => g.DataScope == DataScope.Self));
    }
}
