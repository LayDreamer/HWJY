using HWJY.Marketing.Contracts;

namespace HWJY.Marketing.CampaignDesign.Rules;

public static partial class DesignRules
{
    static readonly BudgetResult EmptyBudget = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    // Independent probabilities are projections only. Funding is checked against hard caps, never expectations.
    static BudgetResult Calculate(DesignConfig c, int used, List<DesignIssue> issues)
    {
        if (c.TargetCount is < 1 or > 1000000) issues.Add(new("targetCount", "TARGET_REQUIRED", "请确认目标数量，最多 100 万"));
        if (c.FeeBps is < 0 or > 10000) issues.Add(new("feeBps", "BAD_RATE", "费用率须在 0 到 10000 基点之间"));
        if (c.UnitCents < 0 || (c.FeeBps > 0 && c.UnitCents == 0))
            issues.Add(new("unitCents", "BAD_UNIT", "按费率试算须提供正的单瓶计价分值"));
        if (c.ChannelCents < 0) issues.Add(new("channelCents", "BAD_CHANNEL_COST", "终端单瓶激励不能为负"));
        if (c.RequestedCents < 1) issues.Add(new("requestedCents", "APPLICATION_REQUIRED", "请确认申请金额，单位为分"));
        if (c.AvailableCents < 0) issues.Add(new("availableCents", "BAD_BALANCE", "样例可用余额不能为负"));
        if (c.Account is not ("fund-a" or "fund-b")) issues.Add(new("account", "ACCOUNT_REQUIRED", "请选择资金来源"));
        if (c.Merchant is not ("merchant-a" or "merchant-b")) issues.Add(new("merchant", "MERCHANT_REQUIRED", "请选择商户"));
        if (c.Payer is not ("org-a" or "org-b")) issues.Add(new("payer", "PAYER_REQUIRED", "请选择费用承担方"));
        // Local evidence IDs are not permissions. The service separately binds the reviewed draft to its actor and revision.
        if ((c.Authorization, c.RequestedCents) is not (("TEST-15000", 1500000) or ("TEST-16000", 1600000)) ||
            c.Account != "fund-a" || c.Merchant != "merchant-a" || c.Payer != "org-a")
            issues.Add(new("authorization", "REAPPLY", "样例授权缺失或与金额、来源、商户、承担方不符，须重新申请"));
        if (c.Pools.Length is < 1 or > 2) issues.Add(new("pools", "POOL_REQUIRED", "请配置主池或附加池，最多两个"));
        var keys = new HashSet<string>();
        decimal hard = 0, expected = 0, theoretical = 0, current = 0, misses = 0, prizes = 0;
        for (int i = 0; i < c.Pools.Length; i++)
        {
            var p = c.Pools[i];
            var prefix = $"pools[{i}]";
            void Issue(string field, string code, string reason) => issues.Add(new($"{prefix}.{field}", code, reason));
            if (p.Key is not ("main" or "extra") || !keys.Add(p.Key))
                Issue("key", "POOL_KEY", "奖池标识无效或重复");
            if (c.Groups.All(g => g.Pool != p.Key)) Issue("key", "ORPHAN_POOL", "奖池未关联任何目标组");
            if (p.Mode is not ("weight" or "probability")) Issue("mode", "POOL_MODE", "请选择固定权重或独立概率");
            bool probability = p.Mode == "probability";
            if (p.Rounds is < 1 or > 10000 || (probability && p.Rounds != 1))
                Issue("rounds", "BAD_ROUNDS", "固定池轮数为 1 至 10000，独立概率只允许一轮");
            if (p.Slots is < 1 or > 1000000) Issue("slots", "BAD_SLOTS", "每轮结果位须为 1 至 100 万");
            if (p.MissCount < 0 || p.MissCount >= p.Slots || (probability && p.MissCount != 0))
                Issue("missCount", "BAD_MISSES", "未中奖数量须小于结果位，独立概率模式填 0");
            if (p.MissValue < 0 || (!probability && (p.MissCount == 0) != (p.MissValue == 0)))
                Issue("missValue", "BAD_MISS_VALUE", "请核对未中奖的权重或概率");
            if (p.SealedSlots < 0 || p.SealedSlots > p.MissCount || (probability && (p.SealedSlots != 0 || p.ContinueOnExhaust)))
                Issue("sealedSlots", "BAD_SEAL", "仅固定池可模拟提前奖尽，封存位不得超过未中奖数");
            if (p.Prizes.Length == 0) Issue("prizes", "PRIZE_REQUIRED", "请至少设置一档奖励");
            decimal count = 0, value = p.MissValue, roundCap = 0, projected = 0;
            for (var j = 0; j < p.Prizes.Length; j++)
            {
                var a = p.Prizes[j];
                var part = $"prizes[{j}]";
                if (a.Kind is not ("cash" or "coupon" or "bottle") || !c.Components.Contains(a.Kind))
                    Issue($"{part}.kind", "PRIZE_COMPONENT", "奖品类型未启用或不受支持");
                if (a.Count < 1 || a.Count > p.Slots)
                    Issue($"{part}.count", "BAD_QUANTITY", "每档须为正整数份，且不超过单轮结果位");
                if (a.PriceCents < 1)
                    Issue($"{part}.priceCents", "BAD_PRICE", "单价须为正整数分");
                if (a.Value < 1 || (probability && a.Value > 10000))
                    Issue($"{part}.value", "BAD_VALUE", "权重或概率必须为正，概率不得超过 10000 基点");
                count += a.Count;
                value += a.Value;
                roundCap += (decimal)a.Count * a.PriceCents;
                projected += (decimal)a.Value * a.PriceCents;
            }
            if (probability)
            {
                if (value != 10000) Issue("missValue", "PROBABILITY_SUM", "各档与未中奖概率合计必须为 10000 基点");
            }
            else
            {
                if (count + p.MissCount != p.Slots)
                    Issue("missCount", "SLOT_SUM", "各档份数与未中奖名额合计须等于每轮结果位");
                if ((decimal)p.MissValue * p.Slots != p.MissCount * value ||
                    p.Prizes.Any(a => (decimal)a.Value * p.Slots != a.Count * value))
                    Issue("prizes", "WEIGHT_RATIO", "固定池各档权重与未中奖权重须和份数等比");
            }
            // Exclude invalid/super-sized inputs before multiplying any aggregate by its horizon.
            if (p.Rounds is < 1 or > 10000 || p.Slots is < 1 or > 1000000 ||
                p.Prizes.Any(a => a.Count is < 1 or > 1000000 || a.PriceCents < 1 || a.Value < 1) ||
                p.SealedSlots < 0 || p.SealedSlots > p.Slots || p.MissCount is < 0 or > 1000000) continue;
            var rounds = p.SealedSlots > 0 && !p.ContinueOnExhaust ? 1 : p.Rounds;
            prizes += count * rounds;
            hard += roundCap * p.Rounds;
            expected += probability ? projected * p.Slots / 10000 : roundCap * rounds;
            theoretical += (decimal)p.Slots * rounds - p.SealedSlots;
            current += p.SealedSlots > 0 ? 0 : p.Slots;
            misses += (decimal)p.MissCount * rounds - p.SealedSlots;
        }

        decimal target = Math.Max(0, c.TargetCount);
        decimal channel = target * Math.Max(0, c.ChannelCents);
        decimal total = hard + channel;
        decimal application = Math.Max(c.RequestedCents, 0);
        decimal balance = Math.Max(c.AvailableCents, 0);
        // Floor policy to avoid granting a fractional cent. Round forecast up for display only.
        decimal policy = c.FeeBps > 0
            ? decimal.Floor(target * Math.Max(0, c.UnitCents) * Math.Min(10000, c.FeeBps) / 10000)
            : application;
        var budget = EmptyBudget with { TargetCount = c.TargetCount, RequestedCents = c.RequestedCents,
            AvailableCents = c.AvailableCents, GapCents = (int)Math.Max(0, application - balance), Used = used };
        if (budget.GapCents > 0) issues.Add(new("availableCents", "INSUFFICIENT_FUNDS", "余额不足，保留原申请，补齐后再校验"));
        if (total > application) issues.Add(new("requestedCents", "COST_EXCEEDS_REQUEST", "各池硬上限与终端激励超过申请总额"));
        if (c.FeeBps > 0 && total > policy) issues.Add(new("feeBps", "POLICY_EXCEEDED", "合计费用超政策上限，请调整奖项和终端激励"));
        if (total > int.MaxValue || policy > int.MaxValue || expected + channel > int.MaxValue ||
            misses > int.MaxValue || theoretical > int.MaxValue || prizes > int.MaxValue)
        {
            issues.Add(new("pools", "OUT_OF_RANGE", "数量或金额超过候选版本可表示范围，请缩减规模"));
            return budget;
        }
        return budget with
        {
            PoolSlots = (int)Math.Max(0, theoretical), PrizeSlots = (int)Math.Max(0, prizes),
            DistinctItems = null, // No signed item-level records in this isolated candidate.
            TheoreticalCount = (int)Math.Min(target, theoretical),
            CurrentCount = issues.Count == 0 ? (int)Math.Min(target, current) : 0,
            GuaranteedCount = 0, // No synthetic promise is a bottle-level guarantee.
            PrizeCents = (int)hard, ChannelCents = (int)channel, TotalCents = (int)total,
            ExpectedCents = (int)decimal.Ceiling(expected + channel), PolicyCents = (int)policy,
            RemainingCents = (int)(Math.Min(policy, application) - total),
            PolicyGapCents = c.FeeBps > 0 ? (int)Math.Max(0, total - policy) : 0,
            AllocationGapCents = (int)Math.Max(0, total - application),
            MissCount = (int)Math.Max(0, misses)
        };
    }
}

