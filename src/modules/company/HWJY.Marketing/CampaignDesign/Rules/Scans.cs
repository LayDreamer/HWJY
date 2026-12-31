using HWJY.Marketing.Contracts;
using System.Text.Json;

namespace HWJY.Marketing.CampaignDesign.Rules;

public static partial class DesignRules
{
    static void ValidateGroups(DesignConfig c, List<DesignIssue> issues,Engagement.OrderTerms? terms)
    {
        if (c.Groups.Length == 0) issues.Add(new("groups", "NO_GROUP", "至少选择一组目标及清册"));
        for (var i = 0; i < c.Groups.Length; i++)
        {
            var g = c.Groups[i];
            void Issue(string field, string code, string reason) => issues.Add(new($"groups[{i}].{field}", code, reason));
            if(terms!=null)
            {
                if(!terms.Matches(g) || g.Stack) Issue("roster","ROSTER_REQUIRED","未匹配有效商品、区域和批次");
            }
            else
            {
            if (g.Product is not ("P17" or "P18")) Issue("product", "PRODUCT_UNKNOWN", "请选择本域已映射商品规格");
            if (g.Batch is not ("OLD-01" or "NEW-01")) Issue("batch", "BATCH_UNKNOWN", "请核对批次及版本");
            if (g.Region is not ("A" or "B")) Issue("region", "REGION_REQUIRED", "请重新确认投放区域");
            if (g.Roster != $"{g.Region}-v1" || g.Region is not ("A" or "B"))
                Issue("roster", "ROSTER_REQUIRED", "目标清册为空或不属于本区域，请重新选择");
            }
            if (g.Priority is < 1 or > 9999) Issue("priority", "BAD_PRIORITY", "请填写 1 至 9999 的优先级，数值越小越优先");
            if (!c.Pools.Any(p => p.Key == g.Pool)) Issue("pool", "UNKNOWN_POOL", "目标组未绑定有效奖池");
            if (g.Stack && (g.StackApproval != "STACK-01" || g.Product != "P17" || g.Batch != "OLD-01" || g.Region != "A"))
                Issue("stackApproval", "STACK_NOT_AUTHORIZED", "叠加须有对应授权，样例仅覆盖 A 区 P17 旧批");
            if (!g.Stack && g.StackApproval != "")
                Issue("stackApproval", "STALE_STACK_APPROVAL", "未选叠加时应移除旧授权");
            for (int j = 0; j < i; j++)
            {
                var previous = c.Groups[j];
                if (g.Product != previous.Product || g.Batch != previous.Batch || g.Region != previous.Region) continue;
                if (g.Stack && previous.Stack && g.Pool == previous.Pool)
                    Issue("pool", "DUPLICATE_POOL", $"同一物品不可通过第 {j + 1} 组重复占用相同奖池");
                else if (g.Priority == previous.Priority && !(g.Stack && previous.Stack))
                    Issue("priority", "PRIORITY_CONFLICT", $"与第 {j + 1} 组同优先级多命中，须消除冲突或明确获准叠加");
            }
        }
    }

    // Only the fields consumed here are projected. The embedded contract fixture also retains source keys,
    // versions and physical references for offline comparison. Neither raw codes nor credentials are accepted.
    sealed record Scope(string SubjectId, string OrgId, string SourceInstance, DateTimeOffset OccurredAt);
    sealed record Recognition(string ProductId, string BatchId, string RelationVersion,
        DateTimeOffset ObservedAt, string Status, string EvidenceRef);
    sealed record ProductInput(string SubjectId, string OrgId, string SourceInstance,
        string SourceKey, string ProductCode, string BatchId, DateTimeOffset OccurredAt);
    sealed record Mapping(string ProductId, string MappingVersion, string? UnitRuleVersion, int? StandardQuantity,
        string? StandardUnit, string Status, string EvidenceRef);
    sealed record Fixture(string CaseId, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, Scope A03Input,
        Recognition A03Output, ProductInput A04Input, Mapping A04Output);
    sealed record Archive(string SourceInstance, string Status, string ProductId, string BatchId, string RelationVersion,
        string MappingVersion, DateTimeOffset OccurredAt, DateTimeOffset ObservedAt, string EvidenceRef);

    static readonly Lazy<Archive?> Archived = new(() =>
    {
        using var stream = typeof(DesignRules).Assembly.GetManifestResourceStream("CampaignDesign.A03.archive.json");
        return stream == null ? null : JsonSerializer.Deserialize<Archive>(stream, JsonSerializerOptions.Web);
    });

    static readonly Lazy<Dictionary<string, Fixture>> Fixtures = new(() =>
    {
        using var stream = typeof(DesignRules).Assembly.GetManifestResourceStream("CampaignDesign.A03-A04.samples.json");
        if (stream is null) return [];
        return JsonSerializer.Deserialize<Fixture[]>(stream, JsonSerializerOptions.Web)?.ToDictionary(f => f.CaseId) ?? [];
    });

    static GroupResult[] Scan(DesignConfig c, string sample, int used, List<DesignIssue> issues)
    {
        GroupResult[] Every(string status, string reason) =>
            c.Groups.Select((_, i) => new GroupResult(i, status, reason, "")).ToArray();
        if (sample == "archive")
        {
            // A03's historical event and later observation are distinct. Sharing an evidence label
            // does not establish a same-version A04 mapping for the historical event.
            var prior = Archived.Value;
            if (prior is not { Status: "Identified", SourceInstance: "ETS-A", BatchId: "OLD-01",
                ProductId: "A-P17", RelationVersion: "R1", MappingVersion: "M1" } || prior.ObservedAt < prior.OccurredAt)
                return Every("pending", "历史识码依据待核");
            return c.Groups.Select((_, i) => new GroupResult(i, "pending",
                $"历史样例发生于 {prior.OccurredAt:yyyy-MM-dd}，缺少同源同时点的商品与单位版本", prior.EvidenceRef)).ToArray();
        }
        if (!Fixtures.Value.TryGetValue(sample is "begin" or "end" or "used" ? "old" : sample, out var fixture))
            return Every("pending", "样例不可用，须核对来源");
        var a = fixture.A03Input;
        var b = fixture.A04Input;
        var code = fixture.A03Output;
        var product = fixture.A04Output;
        if (a.SubjectId != "SUB-A" || a.OrgId != "ORG-A" || a.SourceInstance != "TEST-A" ||
            a.SubjectId != b.SubjectId || a.OrgId != b.OrgId || a.SourceInstance != b.SourceInstance)
            return Every("excluded", "跨主体或来源不一致，同码不可归并");
        if (a.OccurredAt != b.OccurredAt || code.ObservedAt != b.OccurredAt ||
            b.OccurredAt < fixture.ValidFrom || b.OccurredAt >= fixture.ValidUntil ||
            code.Status != "matched" || product.Status != "matched" || code.ProductId != product.ProductId ||
            b.BatchId != code.BatchId || string.IsNullOrWhiteSpace(code.RelationVersion) ||
            string.IsNullOrWhiteSpace(b.SourceKey) || string.IsNullOrWhiteSpace(product.MappingVersion) ||
            string.IsNullOrWhiteSpace(product.UnitRuleVersion) || product.StandardQuantity is null or <= 0 ||
            product.StandardUnit != "瓶" || code.EvidenceRef != product.EvidenceRef || string.IsNullOrWhiteSpace(code.EvidenceRef))
            return Every("pending", "识码、商品版本或单位换算依据待核");
        if (!Beijing(c.Start, out var start) || !Beijing(c.End, out var end) || start >= end)
            return Every("pending", "活动时间待核");
        var at = sample switch { "begin" => start, "end" => end, _ => b.OccurredAt };
        if (at < start || at >= end) return Every("excluded", "不在北京时间有效窗口，含起不含止");
        if (at < fixture.ValidFrom || at >= fixture.ValidUntil)
            return Every("pending", "试扫时点不在样例证据有效期内");
        if (sample == "used" || (used > 0 && used >= c.ParticipationLimit))
            return Every("excluded", "同活动本期已用，修订和优先级均不恢复资格");
        var rows = c.Groups.Select((g, i) =>
        {
            GroupResult Row(string status, string reason) => new(i, status, reason, code.EvidenceRef);
            if (g.Product != product.ProductId) return Row("excluded", "同名商品规格不匹配");
            if (g.Batch != code.BatchId) return Row("excluded", "批次未入选");
            if (g.Region != "A" || g.Roster != "A-v1") return Row("excluded", "未列入 A 区目标清册");
            if (c.Identity != "member" || c.Channel != "retail") return Row("excluded", "样例为零售渠道会员，身份或渠道不符");
            if (g.RequireSale) return Row("pending", "尚无可信售出证据");
            if (issues.Count > 0) return Row("pending", "配置仍有待核项，请查看字段提示");
            return Row("hit", "仅样例命中，未进行开奖或资格确认");
        }).ToArray();

        // Resolve mutually exclusive groups before simulating. A higher-priority pending group cannot be skipped.
        var first = rows.Where(r => r.Status != "excluded").OrderBy(r => c.Groups[r.Index].Priority).FirstOrDefault();
        if (first is null) return rows;
        var winner = c.Groups[first.Index];
        foreach (var r in rows.Where(r => r.Status == "hit" && r.Index != first.Index))
        {
            var g = c.Groups[r.Index];
            if (g.Stack && winner.Stack)
                rows[r.Index] = r with { Reason = "样例叠加授权匹配，仅演示" };
            else
                rows[r.Index] = first.Status == "pending"
                    ? r with { Status = "pending", Reason = "优先组待核，禁止降级重试" }
                    : r with { Status = "excluded", Reason = "优先组已命中，互斥组不降级再抽" };
        }
        return rows;
    }
}

