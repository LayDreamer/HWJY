using System.Data.Common;
using Microsoft.AspNetCore.Http;
using ZhonTai.Admin.Core.Auth;
using ZhonTai.Admin.Core.Consts;
using ZhonTai.Admin.Core.Db.Transaction;
using ZhonTai.Admin.Domain.Role;
using ZhonTai.Admin.Services.User;

namespace HWJY.Marketing.CodeTrace;

internal sealed class TraceAccess(IHttpContextAccessor http, IUser user, IUserService users, UnitOfWorkManagerCloud units)
{
    internal IFreeSql Main => units.GetUnitOfWorkManager(DbKeys.AdminDb).Orm;
    private static TraceFault Denied() => new("CT.Scope","当前账号、原组织或操作范围已失效，请刷新后重新办理");

    // An active department role must itself grant the page and its exact action.
    // Repeat this read with shared locks on the transaction's own connection before writing.
    private const string Grants = """
        SELECT SUBSTRING(p.Code,22) AS Operation
        FROM base_user u
        JOIN base_org o ON o.Id=u.OrgId AND o.Enabled=1 AND o.IsDeleted=0 AND COALESCE(o.TenantId,0)=0
        JOIN base_user_org uo ON uo.UserId=u.Id AND uo.OrgId=o.Id
        JOIN base_user_role ur ON ur.UserId=u.Id
        JOIN base_role r ON r.Id=ur.RoleId AND r.IsDeleted=0 AND r.DataScope=3 AND COALESCE(r.TenantId,0)=0
        JOIN base_role_permission rp ON rp.RoleId=r.Id
        JOIN base_permission p ON p.Id=rp.PermissionId AND p.Enabled=1 AND p.IsDeleted=0 AND p.Type=3
        JOIN base_permission m ON m.Id=p.ParentId AND m.Enabled=1 AND m.IsDeleted=0 AND m.Id IN(73031031,73031032)
        JOIN base_role_permission mp ON mp.RoleId=r.Id AND mp.PermissionId=m.Id
        JOIN base_permission d ON d.Id=m.ParentId AND d.Id=73031030 AND d.Enabled=1 AND d.IsDeleted=0
        JOIN base_role_permission dp ON dp.RoleId=r.Id AND dp.PermissionId=d.Id
        JOIN base_permission_api pa ON pa.PermissionId=p.Id
        JOIN base_api a ON a.Id=pa.ApiId AND a.Enabled=1 AND a.IsDeleted=0 AND a.HttpMethods='POST'
        WHERE u.Id=@uid AND u.OrgId=@org AND u.Enabled=1 AND u.IsDeleted=0 AND COALESCE(u.TenantId,0)=0
          AND p.Code LIKE 'api:admin:code-trace:%'
          AND a.Path=CONCAT('/api/admin/code-trace/',CASE
            WHEN SUBSTRING(p.Code,22) IN ('scope','resolve','list','detail') THEN SUBSTRING(p.Code,22)
            WHEN SUBSTRING(p.Code,22) IN ('M03','M06','M08','P11','Wechat') THEN 'identify'
            ELSE 'execute' END)
        """;

    public async Task<(Actor Actor, string[] Rights)> Current(string? expected, string action)
    {
        var c=http.HttpContext ?? throw Denied();
        if (user.Id<=0 || (user.TenantId??0)!=0 || c.User.Identity?.IsAuthenticated!=true) throw Denied();
        var path = c.Request.Path.Value!;
        var grant=await users.GetDataPermissionAsync(path);
        if(grant?.DataScope!=DataScope.Dept || grant.OrgIds?.Contains(grant.OrgId)!=true) throw Denied();
        var org=grant.OrgId;
        var subject=org switch {73031001=>"A",73031002=>"B",_=>throw Denied()};
        if(action!="scope" && expected!=org.ToString()) throw Denied();
        var actions=Main.Ado.Query<string>(Grants,new {uid=user.Id,org}).Distinct(StringComparer.Ordinal).ToArray();
        if (!actions.Contains(action) || !actions.Contains("scope")) throw Denied();
        c.Items["P0.AuthorizedOrg"]=org;
        return (new Actor(user.Id,subject,org.ToString()), actions);
    }

    public static void Lock(DbTransaction tx,Actor actor,string action)
    {
        using var command=tx.Connection!.CreateCommand();
        command.Transaction=tx;
        command.CommandText=Grants+" FOR SHARE";
        foreach(var (name,value) in new[]{("@uid",actor.UserId),("@org",long.Parse(actor.OrgId))})
        {
            var p=command.CreateParameter();
            p.ParameterName=name;
            p.Value=value;
            command.Parameters.Add(p);
        }
        using var reader=command.ExecuteReader();
        HashSet<string> grants=new(StringComparer.Ordinal);
        while(reader.Read()) grants.Add(reader.GetString(0));
        if (!grants.Contains(action) || !grants.Contains("scope") || !grants.Contains("detail") ||
            (action=="open" && !grants.Contains("resolve"))) throw Denied();
    }
}
