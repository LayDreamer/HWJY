using HWJY.Marketing.Contracts;
using System.Globalization;

namespace HWJY.Marketing.CampaignDesign.Rules;

/// <summary>Version 1 of the local-only M02 component catalogue. No evaluator or executable expressions.</summary>
public static partial class DesignRules
{
    public static Capability[] Capabilities =>
    [
        new("cash", "红包", true, "仅配置面额和数量"),
        new("coupon", "奖券", true, "锁定领取、使用时段和门店"),
        new("bottle", "再来一瓶", true, "实物不可通过撤核恢复资格"),
        new("combo", "常规组合", true, "可按组共享奖池或使用独立奖池"),
        new("poster", "活动海报", true, "使用内置演示素材"),
        new("card", "集卡", false, "中度定制，尚缺集卡策略"),
        new("banquet", "宴席", false, "中度定制，尚缺宴席策略"),
        new("referral", "裂变", false, "复杂定制，须经现有项目流程评估")
    ];

    public static string[] Samples => ["old", "new", "unknown", "used", "other", "begin", "end", "archive"];

    public static DesignConfig Sample(string kind = "cash")
    {
        if (kind is not ("cash" or "coupon" or "bottle" or "combo"))
            throw new ArgumentOutOfRangeException(nameof(kind));
        var group = new DesignGroup("P17", "OLD-01", "A", "A-v1", false, 10, "main", false, "");
        var combo = kind == "combo";
        return new()
        {
            Components = combo ? ["cash", "bottle", "combo", "poster"] : [kind, "poster"],
            Start = "2026-01-01 00:00:00", End = "2030-01-01 00:00:00",
            Identity = "member", Channel = "retail", Period = "day",
            ParticipationLimit = 1, WinLimit = 1, ClaimLimit = 1,
            ClaimStart = "2026-01-01 00:00:00", ClaimEnd = "2030-01-08 00:00:00",
            RedeemStart = "2026-01-01 00:00:00", RedeemEnd = "2030-02-01 00:00:00",
            RedeemStore = "store-a", Material = "spring", MaterialUntil = "2030-02-01 00:00:00",
            Groups = combo ? [group, group with { Product = "P18", Region = "B", Roster = "B-v1" }] : [group],
            Pools =
            [
                new("main", "weight", 1, 1000, 500, 500, 0, false, combo
                    ? [new("cash", 400, 1000, 400), new("bottle", 100, 1500, 100)]
                    : [new(kind, 500, 1000, 500)])
            ],
            TargetCount = 1000, UnitCents = 10000, ChannelCents = 100, FeeBps = 1500,
            RequestedCents = 1500000, AvailableCents = 1500000, Account = "fund-a",
            Merchant = "merchant-a", Payer = "org-a", Authorization = "TEST-15000"
        };
    }

    // Carry only reusable fields. A new activity never inherits a roster, grant, limit usage or budget.
    public static DesignConfig Copy(DesignConfig source) => new()
    {
        Components = [.. source.Components],
        Material = source.Material,
        Identity = source.Identity, Channel = source.Channel, Period = source.Period,
        ParticipationLimit = source.ParticipationLimit, WinLimit = source.WinLimit, ClaimLimit = source.ClaimLimit,
        Groups = source.Groups.Select(g => g with { Region = "", Roster = "", Stack = false, StackApproval = "" }).ToArray(),
        Pools = source.Pools.Select(p => p with { SealedSlots = 0, Prizes = [.. p.Prizes] }).ToArray()
    };

    // The caller additionally binds this value to the activity and its referenced template version.
    public static DesignConfig Responsibility(DesignConfig config) =>
        config with { AvailableCents = 0, Material = "", MaterialUntil = "" };

    static bool Token(string? value) =>
        value is { Length: <= 32 } && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    static bool TimeText(string? value) =>
        value is { Length: <= 19 } && value.All(c => char.IsAsciiDigit(c) || c is ' ' or '-' or ':');

    // Draft safety is stricter than free text but permits incomplete configuration for later repair.
    public static bool Safe(DesignConfig? config) =>
        config is { Components.Length: <= 12, Groups.Length: <= 32, Pools.Length: <= 4 } &&
        config.Components.All(Token) &&
        Token(config.Identity) && Token(config.Channel) && Token(config.Period) && Token(config.RedeemStore) &&
        Token(config.Material) && Token(config.Account) && Token(config.Merchant) && Token(config.Payer) &&
        Token(config.Authorization) &&
        TimeText(config.Start) && TimeText(config.End) && TimeText(config.ClaimStart) && TimeText(config.ClaimEnd) &&
        TimeText(config.RedeemStart) && TimeText(config.RedeemEnd) && TimeText(config.MaterialUntil) &&
        config.Groups.All(g => g is not null && Token(g.Product) && Token(g.Batch) && Token(g.Region) &&
            Token(g.Roster) && Token(g.Pool) && Token(g.StackApproval)) &&
        config.Pools.All(p => p is { Prizes.Length: <= 32 } && Token(p.Key) && Token(p.Mode) &&
            p.Prizes.All(a => a is not null && Token(a.Kind)));

    internal static bool Beijing(string value, out DateTimeOffset result)
    {
        result = default;
        if (!DateTime.TryParseExact(value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var parsed) || parsed.Year < 2000 || parsed.Year > 2099) return false;
        result = new DateTimeOffset(parsed, TimeSpan.FromHours(8));
        return true;
    }

    // Server-side evidence only. Never bind counters from a caller or infer wins from participation.
    public sealed record UsageHistory(int Participated, int? Won, int? Claimed, int? Unclaimed);

    public static TrialResult Evaluate(DesignConfig? config, int used = 0, bool templateEnabled = true,
        string? sample = null, Engagement.OrderTerms? terms=null) =>
        EvaluateHistory(config, used == 0 ? new(0,0,0,0) : new(used,null,null,null),templateEnabled,sample,terms);

    public static TrialResult EvaluateHistory(DesignConfig? config, UsageHistory history,
        bool templateEnabled = true, string? sample = null, Engagement.OrderTerms? terms=null)
    {
        int used = history.Participated;
        var issues = new List<DesignIssue>();
        if (!Safe(config))
            return new(false, [new("config", "UNSAFE_CONFIG", "配置结构、标识或时刻格式超出允许范围")], EmptyBudget, []);
        var c = config!;
        if (!templateEnabled) issues.Add(new("template", "TEMPLATE_DISABLED", "模板已停用，当前版本仅供回查"));
        if (sample != null && !Samples.Contains(sample)) issues.Add(new("sample", "UNKNOWN_SAMPLE", "样例不在本地试扫清单中"));
        ValidateComponents(c, issues);
        ValidateTimeAndLimits(c, history, issues,terms);
        ValidateGroups(c, issues,terms);
        var budget = Calculate(c, used, issues);
        GroupResult[] groups = sample == null || !Samples.Contains(sample) ? [] : Scan(c, sample, used, issues);
        return new(issues.Count == 0, [.. issues], budget, groups);
    }

    static void ValidateComponents(DesignConfig c, List<DesignIssue> issues)
    {
        var allowed = Capabilities.ToDictionary(item => item.Key);
        var seen = new HashSet<string>();
        for (var i = 0; i < c.Components.Length; i++)
        {
            var key = c.Components[i];
            if (!allowed.TryGetValue(key, out var capability) || !capability.Enabled)
                issues.Add(new($"components[{i}]", "UNSUPPORTED_COMPONENT", capability?.Reason ?? "组件未列入能力清单"));
            if (!seen.Add(key)) issues.Add(new($"components[{i}]", "DUPLICATE_COMPONENT", "请勿重复引用组件"));
        }
        if (!seen.Contains("poster")) issues.Add(new("components", "POSTER_REQUIRED", "请启用海报组件"));
        if ((c.Groups.Length > 1 || c.Pools.Length > 1 ||
            c.Pools.SelectMany(p => p.Prizes).Select(a => a.Kind).Distinct().Count() > 1) && !seen.Contains("combo"))
            issues.Add(new("components", "COMBO_REQUIRED", "多组、多池或多种奖励须启用常规组合"));
        if (c.Material is not ("spring" or "harvest"))
            issues.Add(new("material", "MISSING_MATERIAL", "活动海报缺少已登记素材"));
    }

    static void ValidateTimeAndLimits(DesignConfig c, UsageHistory history, List<DesignIssue> issues,Engagement.OrderTerms? terms)
    {
        DateTimeOffset Time(string field, string value)
        {
            if (!Beijing(value, out var at))
                issues.Add(new(field, "TIME_REQUIRED", "请填写完整的北京时间，精确到秒"));
            return at;
        }

        var start = Time("start", c.Start);
        var end = Time("end", c.End);
        var claimStart = Time("claimStart", c.ClaimStart);
        var claimEnd = Time("claimEnd", c.ClaimEnd);
        var materialUntil = Time("materialUntil", c.MaterialUntil);
        if (start >= end) issues.Add(new("end", "INVALID_WINDOW", "结束时刻须晚于开始时刻，含起不含止"));
        if (claimStart >= claimEnd || claimStart < start || claimEnd < end)
            issues.Add(new("claimEnd", "INVALID_CLAIM_WINDOW", "领取时段须有效，开始不早于活动开始，截止不早于活动结束"));
        if (materialUntil <= DateTimeOffset.UtcNow || materialUntil < end)
            issues.Add(new("materialUntil", "MATERIAL_EXPIRED", "海报素材已过期或未覆盖整个活动时段"));
        var redeemable = c.Pools.SelectMany(p => p.Prizes).Any(a => a.Kind is "coupon" or "bottle");
        if (redeemable || c.RedeemStart != "" || c.RedeemEnd != "" || c.RedeemStore != "")
        {
            var redeemStart = Time("redeemStart", c.RedeemStart);
            var redeemEnd = Time("redeemEnd", c.RedeemEnd);
            if (redeemStart >= redeemEnd || redeemStart < claimStart || redeemEnd < claimEnd)
                issues.Add(new("redeemEnd", "INVALID_REDEEM_WINDOW", "请核对锁定的原版核销时段，须覆盖后续领取"));
            if (terms==null ? c.RedeemStore is not ("store-a" or "store-b") : c.RedeemStore!=terms.Shop)
                issues.Add(new("redeemStore", "MISSING_STORE", "请确认原版适用门店"));
        }
        if (c.AllowReuse && !c.Pools.SelectMany(p => p.Prizes).Any(a => a.Kind == "coupon"))
            issues.Add(new("allowReuse", "NO_COUPON", "仅奖券可配置撤核复用，实物不恢复"));
        if (c.Identity is not ("member" or "shop")) issues.Add(new("identity", "IDENTITY_REQUIRED", "请选择参与身份"));
        if (c.Channel is not ("retail" or "dealer")) issues.Add(new("channel", "CHANNEL_REQUIRED", "请选择渠道层级"));
        if (c.Period is not ("day" or "campaign")) issues.Add(new("period", "PERIOD_REQUIRED", "请选择限次周期"));
        if (c.ParticipationLimit is <= 0 or > 10000)
            issues.Add(new("participationLimit", "INVALID_LIMIT", "参与上限须为 1 到 10000 的整数"));
        if (c.WinLimit <= 0 || c.WinLimit > c.ParticipationLimit)
            issues.Add(new("winLimit", "INVALID_LIMIT", "中奖上限须为正且不超过参与上限"));
        if (c.ClaimLimit <= 0 || c.ClaimLimit > c.WinLimit)
            issues.Add(new("claimLimit", "INVALID_LIMIT", "领取上限须为正且不超过中奖上限"));
        var (used, wins, claims, outstanding) = history;
        if (used > 0 && used >= c.ParticipationLimit)
            issues.Add(new("participationLimit", "HISTORY_USED", "同活动本周期已用次数达到上限，修订不能重置"));
        if (used < 0 || wins is not int won || claims is not int claimed || outstanding is not int unclaimed ||
            won < 0 || claimed < 0 || unclaimed < 0 || won > used || claimed > won || unclaimed > won - claimed)
        {
            issues.Add(new("participationLimit","HISTORY_UNKNOWN","参与、中奖、领取或未领责任缺失或不一致，须核对历史"));
            return;
        }
        if (won > 0 && won >= c.WinLimit)
            issues.Add(new("winLimit","HISTORY_WINS","本周期中奖名额已用尽，修订不能重置"));
        if (claimed > 0 && claimed >= c.ClaimLimit)
            issues.Add(new("claimLimit","HISTORY_CLAIMS","本周期领取额度已用尽，修订不能重置"));
        if (c.ParticipationLimit is < 1 or > 10000 || c.WinLimit <= 0 || c.WinLimit > c.ParticipationLimit ||
            c.ClaimLimit <= 0 || c.ClaimLimit > c.WinLimit || start >= end || claimStart >= claimEnd) return;

        // Worst case for one identity: a remaining participation may win once. Outstanding
        // claims predate this revision and continue to consume the original claim capacity.
        int possibleWins = Math.Max(0, Math.Min(c.ParticipationLimit - used, c.WinLimit - won));
        int remainingClaims = Math.Max(0, c.ClaimLimit - claimed);
        if ((long)unclaimed + possibleWins <= remainingClaims) return;
        // End instants are exclusive. A deadline exactly at midnight creates no new claim day.
        bool canCrossDay = c.Period == "day" &&
            claimEnd.AddTicks(-1).Date > (claimStart > end.AddTicks(-1) ? claimStart.Date : end.AddTicks(-1).Date);
        issues.Add(canCrossDay
            ? new("claimLimit","CLAIM_CARRY_REVIEW","待核跨日领取及未领责任结转规则，不预支下一日名额")
            : new("claimLimit","CLAIM_CAPACITY","未领责任及本周期可能新增中奖超过可领取次数，存在兑现风险，须复核"));
    }
}

