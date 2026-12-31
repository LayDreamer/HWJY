using ZhonTai.Admin.Core.Consts;
using ZhonTai.Admin.Domain.User;
using ZhonTai.Admin.Services.Auth.Dto;

namespace ZhonTai.Admin.Services.Auth;

public partial class AuthService
{
    // Only the development gateway uses these virtual routes. Keep the main catalog unchanged.
    private async Task<bool> LocalDemoAccess(string platform)
    {
        string Env(string key) => System.Environment.GetEnvironmentVariable(key);
        if (Env("HWJY_LOCAL_DEMO") != "synthetic-v1" || Env("DOTNET_ENVIRONMENT") != "Development"
            || Env("ASPNETCORE_ENVIRONMENT") != "Development" || Env("DB_HOST") != "mysql"
            || Env("HWJY_FORMAL_PROFILE") != null || platform != AdminConsts.WebName
            || !User.PlatformAdmin || User.Id != 161223411986501L || (User.TenantId ?? 0) != 0) return false;
        return await _userRep.Value.Select.Where(u => u.Id == User.Id && u.Enabled && u.UserName == "admin"
            && u.Type == UserType.PlatformAdmin && u.OrgId == 189097691009093L && (u.Status == null || (int)u.Status == 0)).AnyAsync();
    }

    private static IEnumerable<string> LocalDemoButtons()
    {
        foreach (var action in "scope page options detail create edit enable disable".Split(' '))
            yield return "api:admin:catalog:" + action;
        foreach (var action in ("activity-scope backfill board browse catalog chain change configure detail dispatch export " +
            "handle issue issues maintain preview product product-scope products raw rebuild replay resolve run runs sandbox-scope trace unified").Split(' '))
            yield return "api:admin:nanda:" + action;
    }

    private static IEnumerable<AuthUserMenuOutput> LocalDemoMenus()
    {
        AuthUserMenuOutput Entry(long id, long parent, string label, string path, string view, string icon, string name = null) =>
            new() { Id = id, ParentId = parent, Path = path, Name = name ?? $"localDemo{id}", ViewPath = view,
                Label = label, Icon = "ele-" + icon, Sort = (int)(id % 1000), IsKeepAlive = false };
        yield return Entry(8900100,0,"数据采集","/g1",null,"Connection","demoCollection");
        yield return Entry(8900101,8900100,"南大采集中心","/g1/center","g1/center/index","Monitor");
        yield return Entry(8900102,8900100,"采集任务管理","/g1/runs","g1/runs/index","Timer");
        yield return Entry(8900103,8900100,"南大来源商品","/g1/products","g1/products/index","Box");
        yield return Entry(8900104,8900100,"业务追溯","/g1/trace","g1/trace/index","Search");
        yield return Entry(8900200,0,"数据治理","/data01",null,"DataAnalysis","demoGovernance");
        yield return Entry(8900201,8900200,"治理工作台","/data01/center","data01/Center","DataBoard");
        yield return Entry(8900202,8900200,"统一商品管理","/data01/unified","g1/unified/index","Goods");
        yield return Entry(8900203,8900200,"单位换算复核","/data01/unit-review","g1/unit-review/index","ScaleToOriginal");
        yield return Entry(8900204,8900200,"商品与单位","/data01/catalog","public/catalog/index","Collection");
        yield return Entry(8900300,0,"营销管理","/marketing",null,"Present","demoMarketing");
        yield return Entry(8900301,8900300,"渠道与库存","/marketing/channel","marketing/channel/index","Van");
        yield return Entry(8900302,8900300,"盘点与期初预检","/marketing/stocktake","marketing/stocktake/index","Finished");
        yield return Entry(8900303,8900300,"会员与活动","/marketing/workspace","marketing/workspace/index","Ticket");
        yield return Entry(8900304,8900300,"活动设计","/marketing/campaign-design","marketing/campaign-design/index","EditPen");
        yield return Entry(8900305,8900300,"双码追溯","/marketing/trace","marketing/codeTrace/trace/index","Search");
        yield return Entry(8900306,8900300,"异常码核查","/marketing/cases","marketing/codeTrace/cases/index","Tickets");
    }
}
