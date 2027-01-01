using System.Data;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FreeSql;
using Hwjy.Public.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using Yitter.IdGenerator;
using ZhonTai.Admin.Core.Consts;
using ZhonTai.Admin.Core.Db.Transaction;
using ZhonTai.Admin.Core.Dto;
using ZhonTai.Admin.Core.Handlers;
using ZhonTai.Admin.Services;
using ZhonTai.Admin.Services.User;
using ZhonTai.DynamicApi;
using ZhonTai.DynamicApi.Attributes;

namespace Hwjy.Public;

/// <summary>商品与单位（PUB-01，内部候选 v1-r1）</summary>
[DynamicApi(Area = AdminConsts.AreaName)]
[OperationMetadataOnly]
public partial class CatalogService(UnitOfWorkManagerCloud manager, IHttpContextAccessor http, ICatalogScope scope,
    FluentValidation.IValidator<CatalogEdit> validator) : BaseService, IDynamicApi, ICatalog
{
    private IFreeSql Db => manager.GetUnitOfWorkManager(DbKeys.AdminDb).Orm;
    private HttpContext Context => http.HttpContext ?? throw ResultOutput.Exception("需要登录", "Pub.Scope", 403);

    private async Task<CatalogAccess> Access(string action, string? expectedOrgId = null)
    {
        if (!string.Equals(Context.Request.Path.Value?.TrimEnd('/'), "/api/admin/catalog/" + action, StringComparison.OrdinalIgnoreCase))
            throw ResultOutput.Exception("调用上下文不匹配", "Pub.Scope", 403);
        var access = await scope.ResolveAsync(User.Id, User.TenantId);
        if (action != "scope" && expectedOrgId != access.Org.ToString(System.Globalization.CultureInfo.InvariantCulture))
            throw ResultOutput.Exception("当前组织已变更，请重新查询", "Pub.Scope", 403);
        return access;
    }

    private static Expression<Func<CatalogItem, bool>> Visible(CatalogAccess a, string kind)
    {
        if (kind is not ("unit" or "product")) throw ResultOutput.Exception("资料类型无效", "Pub.Kind");
        return x => x.SubjectId == a.Subject && x.OrgId == a.Org && x.Kind == kind &&
            !x.IsDeleted && (!a.SelfOnly || x.CreatedUserId == a.Actor);
    }

    private static long Id(string? raw) => long.TryParse(raw, out var id) && id > 0 && raw == id.ToString()
        ? id : throw ResultOutput.Exception("标识无效", "Pub.Id");

    [HttpGet]
    public async Task<CatalogOrganization> ScopeAsync()
    {
        var a = await Access("scope");
        return new(a.Org.ToString(), a.OrgName);
    }

    [HttpGet]
    public Task<CatalogPage> PageAsync(string kind, [FromQuery] string? expectedOrgId, int page = 1, int size = 20, string? keyword = null) =>
        Query("page", kind, expectedOrgId, page, size, keyword);

    [HttpGet]
    public Task<CatalogPage> OptionsAsync(string kind, [FromQuery] string? expectedOrgId, int page = 1, int size = 20, string? keyword = null) =>
        Query("options", kind, expectedOrgId, page, size, keyword);

    [HttpGet]
    public async Task<CatalogRow> DetailAsync(string kind, string id, [FromQuery] string? expectedOrgId)
    {
        var page = await Query("detail", kind, expectedOrgId, 1, 1, null, id);
        return page.Items.SingleOrDefault() ?? throw ResultOutput.Exception("资料不可用", "Pub.Missing");
    }

    private async Task<CatalogPage> Query(string action, string kind, string? expectedOrgId, int page, int size, string? keyword, string? id = null)
    {
        var a = await Access(action, expectedOrgId);
        if (page is < 1 or > 100000 || size is < 1 or > 100 || keyword?.Length > 60)
            throw ResultOutput.Exception("分页或筛选条件无效", "Pub.Query");
        var q = Db.Select<CatalogItem>().Where(Visible(a, kind));
        if (action == "options") q.Where(x => x.Enabled);
        if (action == "detail")
        {
            var key = Id(id);
            q.Where(x => x.Id == key);
        }
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            // Code is ascii_bin. A non-ASCII substring cannot match it and MySQL rejects that LIKE.
            if (keyword.All(char.IsAscii))
                q.Where(x => x.Code.Contains(keyword) || x.Name.Contains(keyword) || x.Spec.Contains(keyword));
            else
                q.Where(x => x.Name.Contains(keyword) || x.Spec.Contains(keyword));
        }

        // Count and page use the same unit visibility constraint, including Self.
        if (kind == "product")
        {
            var options = action == "options";
            q.Where(x => Db.Select<CatalogItem>().As("u")
                .Where(u => u.Id == x.UnitId && u.Kind == "unit" && u.OrgId == x.OrgId && u.SubjectId == x.SubjectId &&
                    !u.IsDeleted && (!options || u.Enabled) && (!a.SelfOnly || u.CreatedUserId == a.Actor)).Any());
        }
        var count = checked((int)await q.CountAsync());
        var items = await q.OrderByDescending(x => x.Id).Page(page, size).ToListAsync();
        var units = new Dictionary<long, string>();
        if (kind == "product" && items.Count > 0)
        {
            var ids = items.Select(x => x.UnitId!.Value).Distinct().ToArray();
            var refs = Db.Select<CatalogItem>().Where(Visible(a, "unit")).Where(x => ids.Contains(x.Id));
            if (action == "options") refs.Where(x => x.Enabled);
            units = (await refs.ToListAsync()).ToDictionary(x => x.Id, x => x.Name);
        }
        return new(count, items.Where(x => !x.UnitId.HasValue || units.ContainsKey(x.UnitId.Value))
            .Select(x => new CatalogRow(x.Id.ToString(), x.Code, x.Name, x.Spec, x.UnitId?.ToString(),
                x.UnitId.HasValue ? units[x.UnitId.Value] : null, x.Enabled, x.Revision)).ToList());
    }

    [HttpPost]
    public Task<string> CreateAsync(string kind, [FromQuery] string? expectedOrgId, [FromBody] CatalogEdit input,
        [FromHeader(Name = "Idempotency-Key")] string? requestId) => Write("create", kind, expectedOrgId, null, 0, input, requestId);

    [HttpPost]
    public Task<string> EditAsync(string kind, string id, int revision, [FromQuery] string? expectedOrgId, [FromBody] CatalogEdit input,
        [FromHeader(Name = "Idempotency-Key")] string? requestId) => Write("edit", kind, expectedOrgId, id, revision, input, requestId);

    [HttpPost]
    public Task<string> EnableAsync(string kind, string id, int revision, [FromQuery] string? expectedOrgId,
        [FromHeader(Name = "Idempotency-Key")] string? requestId) => Write("enable", kind, expectedOrgId, id, revision, null, requestId);

    [HttpPost]
    public Task<string> DisableAsync(string kind, string id, int revision, [FromQuery] string? expectedOrgId,
        [FromHeader(Name = "Idempotency-Key")] string? requestId) => Write("disable", kind, expectedOrgId, id, revision, null, requestId);

    private static string Hash(string raw) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));

    private async Task<string> Write(string action, string kind, string? expectedOrgId, string? id, int revision, CatalogEdit? input, string? requestId)
    {
        using var tx = manager.Begin(DbKeys.AdminDb, isolationLevel: IsolationLevel.ReadCommitted);
        var db = tx.Orm;
        try
        {
            var a = await Access(action, expectedOrgId);
            var visible = Visible(a, kind);
            var create = action == "create";
            var target = create ? YitIdHelper.NextId() : Id(id);
            if (requestId?.Length != 36 || !Guid.TryParseExact(requestId, "D", out var key) || key == Guid.Empty ||
                (!create && revision is < 1 or int.MaxValue))
                throw ResultOutput.Exception("请检查请求标识和版本", "Pub.Request");
            if (action is "create" or "edit" && (input == null || !(await validator.ValidateAsync(input)).IsValid ||
                (kind == "product" ? string.IsNullOrWhiteSpace(input.Spec) || input.UnitId == null :
                    input.Spec.Length != 0 || input.UnitId != null)))
                throw ResultOutput.Exception("请检查编码、名称、规格和单位", "Pub.Input");

            // Serialize the same command even when a client incorrectly rebinds it to a new organization.
            // The receipt's OrgId stays immutable. Pre-R1 receipts remain replayable in their original scope.
            var legacy = Hash($"{a.Subject}/{a.Org}/{a.Actor}/{action}/{key:D}");
            var request = await db.Select<CatalogAudit>().Where(x => x.RequestId == legacy &&
                    x.SubjectId == a.Subject && x.OrgId == a.Org && x.ActorId == a.Actor).AnyAsync()
                ? legacy
                : Hash($"pub01-r1/{a.Subject}/{a.Actor}/{action}/{key:D}");
            var digest = Hash(JsonSerializer.Serialize(new { kind, id, revision, input }));
            var receipt = new CatalogAudit { RequestId = request, Digest = digest, SubjectId = a.Subject, OrgId = a.Org,
                ActorId = a.Actor, ItemId = target, Kind = kind, Operation = action, Revision = revision + 1, OccurredUtc = DateTime.UtcNow };
            try { await db.Insert(receipt).ExecuteAffrowsAsync(); }
            catch (Exception ex) when (ex.GetBaseException() is MySqlException { Number: 1062 })
            {
                var old = await db.Select<CatalogAudit>().Where(x => x.RequestId == request).FirstAsync();
                if (old == null || old.SubjectId != a.Subject || old.OrgId != a.Org || old.ActorId != a.Actor ||
                    old.Operation != action || old.Digest != digest)
                    throw ResultOutput.Exception("相同请求标识对应不同组织或内容", "Pub.Conflict");
                var previous = await db.Select<CatalogItem>().Where(visible).Where(x => x.Id == old.ItemId).FirstAsync();
                if (previous == null || !await UnitVisible(db, a, previous))
                    throw ResultOutput.Exception("资料不可用", "Pub.Missing");
                tx.Rollback();
                return old.ItemId.ToString();
            }

            var row = create ? new CatalogItem { Id = target, Kind = kind, SubjectId = a.Subject, OrgId = a.Org,
                CreatedUserId = a.Actor, CreatedTime = DateTime.UtcNow, Enabled = true } :
                await db.Select<CatalogItem>().Where(visible).Where(x => x.Id == target).ForUpdate().FirstAsync();
            if (row == null || (!create && (row.Revision != revision || row.Enabled == (action == "enable") ||
                !await UnitVisible(db, a, row))))
                throw ResultOutput.Exception("记录已变更或状态不允许，请刷新", "Pub.Stale");

            if (!create && Context.RequestServices.GetService(typeof(INdProducts)) is INdProducts intake &&
                (intake.Governed(tx.GetOrBeginTransaction()!,a.Org,target) ||
                 kind=="unit" && await db.Select<CatalogItem>().Where(x=>x.OrgId==a.Org && x.UnitId==target &&
                    x.SubjectId==a.Subject && !x.IsDeleted).AnyAsync()))
                throw ResultOutput.Exception("已关联商品，请从商品治理处理","Nd.Managed");
            if (input != null)
            {
                row.Code = input.Code;
                row.Name = input.Name.Trim();
                row.Spec = input.Spec.Trim();
                row.UnitId = kind == "product" ? Id(input.UnitId) : null;
            }
            row.Enabled = action != "disable";
            row.Revision = revision + 1;
            if (row.UnitId is long unit)
            {
                // Serialize active product writes with disabling the referenced unit.
                var linked = await db.Select<CatalogItem>().Where(Visible(a, "unit")).Where(x => x.Id == unit)
                    .ForUpdate().FirstAsync();
                if (linked == null || (row.Enabled && !linked.Enabled))
                    throw ResultOutput.Exception("单位不可用", "Pub.Unit");
            }
            if (kind == "unit" && !row.Enabled && await db.Select<CatalogItem>().Where(x =>
                x.SubjectId == a.Subject && x.OrgId == a.Org && x.UnitId == target && x.Enabled && !x.IsDeleted).AnyAsync())
                throw ResultOutput.Exception("仍有启用的商品使用此单位", "Pub.InUse");

            if (create) await db.Insert(row).ExecuteAffrowsAsync();
            else if (await db.Update<CatalogItem>().Where(visible).Where(x => x.Id == target && x.Revision == revision)
                .Set(x => x.Code, row.Code).Set(x => x.Name, row.Name).Set(x => x.Spec, row.Spec).Set(x => x.UnitId, row.UnitId)
                .Set(x => x.Enabled, row.Enabled).Set(x => x.Revision, row.Revision)
                .Set(x => x.ModifiedUserId, a.Actor).Set(x => x.ModifiedTime, DateTime.UtcNow).ExecuteAffrowsAsync() != 1)
                throw ResultOutput.Exception("记录已更新，请刷新", "Pub.Stale");
            tx.Commit();
            return target.ToString();
        }
        catch (Exception ex) when (ex.GetBaseException() is MySqlException { Number: 1062 })
        {
            tx.Rollback();
            throw ResultOutput.Exception("当前组织内该编码已存在", "Pub.Duplicate");
        }
        catch { tx.Rollback(); throw; }
    }

    private static Task<bool> UnitVisible(IFreeSql db, CatalogAccess a, CatalogItem item) =>
        item.UnitId is long unit
            ? db.Select<CatalogItem>().Where(Visible(a, "unit")).Where(x => x.Id == unit).AnyAsync()
            : Task.FromResult(true);
}
