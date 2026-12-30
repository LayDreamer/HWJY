using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FreeSql;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using MySqlConnector;
using Yitter.IdGenerator;
using ZhonTai.Admin.Core.Consts;
using ZhonTai.Admin.Core.Db.Transaction;
using ZhonTai.Admin.Core.Dto;
using ZhonTai.Admin.Domain.Role;
using ZhonTai.Admin.Services;
using ZhonTai.Admin.Services.User;
using ZhonTai.DynamicApi;
using ZhonTai.DynamicApi.Attributes;

namespace Hwjy.G0;

/// <summary>商品分类（仅 G0 开发验证）</summary>
[DynamicApi(Area = AdminConsts.AreaName)]
public class CategoryService(UnitOfWorkManagerCloud manager, IUserService users, IHttpContextAccessor http,
    IHostEnvironment environment, FluentValidation.IValidator<CategoryEdit> validator) : BaseService, IDynamicApi
{
    private IFreeSql Db => manager.GetUnitOfWorkManager(DbKeys.AdminDb).Orm;
    private long Subject => User.TenantId ?? 0;

    // Single-organization validation slice. Never broaden a partial scope.
    private async Task<(long Org, Expression<Func<Category,bool>> Predicate)> Scope()
    {
        if (!environment.IsDevelopment() || User.Id <= 0 || Subject < 0)
            throw ResultOutput.Exception("当前主体不可用", "G0.Subject", 403);
        var scope = await users.GetDataPermissionAsync(http.HttpContext!.Request.Path.Value);
        if (scope == null || scope.OrgId <= 0 || !Enum.IsDefined(scope.DataScope))
            throw ResultOutput.Exception("无可用组织", "G0.Scope", 403);
        long subject = Subject, org = scope.OrgId, user = User.Id;
        bool self = scope.DataScope == DataScope.Self;
        if (!self && scope.DataScope != DataScope.All && scope.OrgIds?.Contains(org) != true)
            throw ResultOutput.Exception("无组织权限", "G0.Scope", 403);
        return (org, x => x.SubjectId == subject && x.OrgId == org && !x.IsDeleted && (!self || x.CreatedUserId == user));
    }

    private static CategoryRow Row(Category x) => new(x.Id.ToString(), x.Code, x.Name, x.Enabled, x.Revision);

    [HttpGet]
    public async Task<CategoryPage> GetPageAsync(int page = 1, int size = 10, string? keyword = null)
    {
        if (page is < 1 or > 100000 || size is < 1 or > 100 || keyword?.Length > 60)
            throw ResultOutput.Exception("分页或筛选条件无效", "G0.Query");
        var scope = await Scope();
        var q = Db.Select<Category>().Where(scope.Predicate);
        if (!string.IsNullOrWhiteSpace(keyword)) q.Where(x => x.Code.Contains(keyword) || x.Name.Contains(keyword));
        var total = await q.CountAsync();
        var items = await q.OrderByDescending(x => x.Id).Page(page,size).ToListAsync();
        return new(total, items.ConvertAll(Row));
    }

    [HttpGet]
    public async Task<CategoryRow> GetAsync(string id)
    {
        var key = Parse(id);
        var scope = await Scope();
        var item = await Db.Select<Category>().Where(scope.Predicate).Where(x => x.Id == key).FirstAsync();
        return item == null ? throw ResultOutput.Exception("分类不存在", "G0.Missing") : Row(item);
    }

    private static long Parse(string id) => long.TryParse(id, out var key) && key > 0 ? key
        : throw ResultOutput.Exception("分类编号无效", "G0.Id");

    [HttpPost]
    public Task<string> AddAsync([FromBody] CategoryEdit input) => Write("add", 0, 0, input);

    [HttpPost]
    public Task<string> UpdateAsync(string id, int revision, [FromBody] CategoryEdit input) =>
        Write("update", Parse(id), revision, input);

    [HttpPost]
    public Task<string> DisableAsync(string id, int revision) => Write("disable", Parse(id), revision, null);

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private async Task<string> Write(string action, long id, int revision, CategoryEdit? input)
    {
        var scope = await Scope();
        if (!Guid.TryParse(http.HttpContext!.Request.Headers["Idempotency-Key"].ToString(), out var key) ||
            key == Guid.Empty || (id > 0 && revision < 1) || (action != "disable" && input == null))
            throw ResultOutput.Exception("请检查请求标识和版本", "G0.Request");
        if (input != null && !(await validator.ValidateAsync(input)).IsValid)
            throw ResultOutput.Exception("请输入有效的分类编码和名称", "G0.Input");
        var request = Hash($"{Subject}/{scope.Org}/{User.Id}/{action}/{key:D}");
        var digest = Hash(JsonSerializer.Serialize(new { id, revision, input }));
        var target = id == 0 ? YitIdHelper.NextId() : id;
        using var tx = manager.Begin(DbKeys.AdminDb);
        var db = tx.Orm;
        try
        {
            await db.Insert(new CategoryCommand { RequestId = request, Digest = digest, CategoryId = target }).ExecuteAffrowsAsync();
            if (id == 0)
            {
                await db.Insert(new Category { Id = target, SubjectId = Subject, OrgId = scope.Org, Code = input!.Code,
                    Name = input.Name.Trim(), Revision = 1, Enabled = true, CreatedUserId = User.Id, CreatedTime = DateTime.UtcNow }).ExecuteAffrowsAsync();
            }
            else
            {
                var update = db.Update<Category>().Where(scope.Predicate).Where(x => x.Id == id && x.Enabled && x.Revision == revision)
                    .Set(x => x.Revision, revision + 1).Set(x => x.ModifiedUserId, User.Id).Set(x => x.ModifiedTime, DateTime.UtcNow);
                if (input == null) update.Set(x => x.Enabled, false);
                else update.Set(x => x.Code, input.Code).Set(x => x.Name, input.Name.Trim());
                if (await update.ExecuteAffrowsAsync() != 1)
                    throw ResultOutput.Exception("记录不可用或已更新，请刷新", "G0.Stale");
            }
            tx.Commit();
            return target.ToString();
        }
        catch (Exception ex) when (ex.GetBaseException() is MySqlException { Number: 1062 })
        {
            tx.Rollback();
            var previous = await Db.Select<CategoryCommand>().Where(x => x.RequestId == request).FirstAsync();
            if (previous == null) throw ResultOutput.Exception("分类编码已存在", "G0.Duplicate");
            if (previous.Digest != digest) throw ResultOutput.Exception("重复请求内容不一致", "G0.Conflict");
            return previous.CategoryId.ToString();
        }
        catch { tx.Rollback(); throw; }
    }
}
