using System;
using System.IO;
using System.Security.Claims;
using System.Threading.Tasks;
using FreeSql;
using ZhonTai.Admin.Services.User;
using Microsoft.AspNetCore.Http;
using Xunit;
using ZhonTai.Admin.Core.Auth;
using ZhonTai.Admin.Core.Exceptions;

namespace ZhonTai.Admin.Tests.Acceptance;

/// <summary>SQLite 权限组合回归。HTTP、JWT 和 MySQL 另在隔离环境核对。</summary>
[Trait("P0Gate", "Required")]
public sealed class CatalogScopeTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"pub01-{Guid.NewGuid():N}.db");
    private readonly IFreeSql _db;
    private readonly DefaultHttpContext _context = new();

    public CatalogScopeTests()
    {
        _db = new FreeSqlBuilder().UseConnectionString(DataType.Sqlite, $"Data Source={_file};Pooling=false").Build();
        _context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimAttributes.UserId, "1"), new Claim(ClaimAttributes.UserType, "1")], "fixture"));
        _context.Request.Method = "GET";
        _context.Request.Path = "/api/admin/catalog/options";
        _context.Request.QueryString = new QueryString("?expectedOrgId=2");

        // 3 号角色授权只看本人。4 号角色可看全部，但未授予本功能。
        foreach (var sql in new[]
        {
            "create table base_user (Id bigint, TenantId bigint, OrgId bigint, Type int, Status int, IsDeleted int, Enabled int)",
            "create table base_user_org (UserId bigint, OrgId bigint)",
            "create table base_org (Id bigint, TenantId bigint, Name text, IsDeleted int, Enabled int)",
            "create table base_user_role (UserId bigint, RoleId bigint)",
            "create table base_role (Id bigint, TenantId bigint, Type int, DataScope int, IsDeleted int)",
            "create table base_role_org (RoleId bigint, OrgId bigint)",
            "create table base_role_permission (RoleId bigint, PermissionId bigint)",
            "create table base_permission (Id bigint, ParentId bigint, Type int, Path text, Code text, IsDeleted int, Enabled int)",
            "create table base_permission_api (PermissionId bigint, ApiId bigint)",
            "create table base_api (Id bigint, Path text, HttpMethods text, IsDeleted int, Enabled int)",
            "insert into base_user values (1,null,2,1,null,0,1)",
            "insert into base_user_org values (1,2)",
            "insert into base_org values (2,null,'组织甲',0,1)",
            "insert into base_user_role values (1,3),(1,4)",
            "insert into base_role values (3,null,2,4,0),(4,null,2,1,0)",
            "insert into base_role_permission values (3,5),(3,6),(4,5)",
            "insert into base_permission values (5,0,2,'/platform/system/catalog',null,0,1),(6,5,3,null,'api:admin:catalog:options',0,1)",
            "insert into base_permission_api values (6,7)",
            "insert into base_api values (7,'/api/admin/catalog/options','GET',0,1)"
        }) _db.Ado.ExecuteNonQuery(sql);
    }

    [Theory]
    [InlineData("ndpage","GET")]
    [InlineData("ndsubmit","POST")]
    [InlineData("ndreview","POST")]
    public async Task ProductPermissionsRequireCurrentMenuRoleAndLiveAccount(string action,string method)
    {
        _context.Request.Method=method;
        _context.Request.Path="/api/admin/catalog/"+action;
        _db.Ado.ExecuteNonQuery("update base_permission set Code=@code where Id=6",new {code="api:admin:catalog:"+action});
        _db.Ado.ExecuteNonQuery("update base_api set Path=@path,HttpMethods=@method where Id=7",new {path=_context.Request.Path.Value,method});
        await Denied();
        _db.Ado.ExecuteNonQuery("update base_permission set Path='/platform/nd/products' where Id=5");
        Assert.Equal(2,(await Access()).Org);
        _db.Ado.ExecuteNonQuery("update base_user set Enabled=0"); await Denied();
        _db.Ado.ExecuteNonQuery("update base_user set Enabled=1");
        _db.Ado.ExecuteNonQuery("delete from base_role_permission where RoleId=3 and PermissionId=6");
        await Denied();
    }

    private Task<CatalogAccess> Access() => CatalogScope.ResolveAsync(_db, 1, null, _context);

    private async Task Denied()
    {
        var error = await Assert.ThrowsAsync<AppException>(Access);
        Assert.Equal("Pub.Scope", error.AppCode);
        Assert.Equal(403, error.StatusCode);
    }

    [Fact]
    public async Task CustomScopeRequiresTheSameRoleAndCurrentOrganization()
    {
        Assert.Equal(new CatalogAccess(0, 2, "组织甲", 1, true), await Access());
        _db.Ado.ExecuteNonQuery("update base_role set DataScope=5 where Id=3");
        await Denied();
        _db.Ado.ExecuteNonQuery("insert into base_role_org values (3,9),(4,2)");
        await Denied();
        _db.Ado.ExecuteNonQuery("insert into base_role_org values (3,2)");
        Assert.False((await Access()).SelfOnly);
        _db.Ado.ExecuteNonQuery("delete from base_role_org where RoleId=3 and OrgId=2");
        await Denied();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task OrganizationScopeDoesNotPermitClientSelection(int scope)
    {
        _db.Ado.ExecuteNonQuery("update base_role set DataScope=@scope where Id=3", new { scope });
        _context.Request.QueryString = new QueryString("?expectedOrgId=2&orgId=2");
        Assert.Equal(new CatalogAccess(0, 2, "组织甲", 1, false), await Access());
        _context.Request.QueryString = new QueryString("?expectedOrgId=2&OrgId=9");
        await Denied();
        _context.Request.QueryString = new QueryString("?expectedOrgId=2&orgId=2&orgId=9");
        await Denied();
    }

    [Theory]
    [InlineData("update base_user set Enabled=0")]
    [InlineData("update base_user set Status=3")]
    [InlineData("update base_user set TenantId=99")]
    [InlineData("update base_user set Type=0")]
    [InlineData("delete from base_user_org")]
    [InlineData("update base_org set Enabled=0")]
    [InlineData("update base_org set TenantId=99")]
    [InlineData("delete from base_user_role where RoleId=3")]
    [InlineData("update base_role set IsDeleted=1 where Id=3")]
    [InlineData("update base_role set TenantId=99 where Id=3")]
    [InlineData("update base_role set DataScope=99 where Id=3")]
    [InlineData("delete from base_role_permission where RoleId=3 and PermissionId=5")]
    [InlineData("delete from base_role_permission where RoleId=3 and PermissionId=6")]
    [InlineData("update base_permission set Enabled=0 where Id=5")]
    [InlineData("update base_permission set Enabled=0 where Id=6")]
    [InlineData("delete from base_permission_api")]
    [InlineData("update base_api set Enabled=0")]
    [InlineData("update base_api set HttpMethods='POST'")]
    public async Task SamePrincipalLosesAccessAfterRevocation(string change)
    {
        Assert.True((await Access()).SelfOnly);
        _db.Ado.ExecuteNonQuery(change);
        await Denied();
    }

    [Theory]
    [InlineData("page", "GET")]
    [InlineData("detail", "GET")]
    [InlineData("options", "GET")]
    [InlineData("create", "POST")]
    [InlineData("edit", "POST")]
    [InlineData("enable", "POST")]
    [InlineData("disable", "POST")]
    public async Task NewPrimaryOrganizationWithSameGrantRejectsOldPage(string action, string method)
    {
        _context.Request.Method = method;
        _context.Request.Path = "/api/admin/catalog/" + action;
        _db.Ado.ExecuteNonQuery("update base_permission set Code=@code where Id=6", new { code = "api:admin:catalog:" + action });
        _db.Ado.ExecuteNonQuery("update base_api set Path=@path, HttpMethods=@method where Id=7",
            new { path = _context.Request.Path.Value, method });
        Assert.Equal(2, (await Access()).Org);
        _db.Ado.ExecuteNonQuery("insert into base_org values (9,null,'组织乙',0,1)");
        _db.Ado.ExecuteNonQuery("insert into base_user_org values (1,9)");
        _db.Ado.ExecuteNonQuery("update base_user set OrgId=9");
        await Denied();
        _context.Request.QueryString = new QueryString("?expectedOrgId=9");
        Assert.Equal(9, (await Access()).Org);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?orgId=2")]
    [InlineData("?expectedOrgId=")]
    [InlineData("?expectedOrgId=02")]
    [InlineData("?expectedOrgId=2&expectedOrgId=2")]
    [InlineData("?expectedOrgId=2&ExpectedOrgId=9")]
    public async Task RequireOneCanonicalOrganizationCondition(string query)
    {
        _context.Request.QueryString = new QueryString(query);
        await Denied();
    }

    public void Dispose()
    {
        _db.Dispose();
        File.Delete(_file);
    }
}
