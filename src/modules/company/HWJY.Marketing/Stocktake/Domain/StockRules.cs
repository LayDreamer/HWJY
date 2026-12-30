using System;
using System.Collections.Generic;
using System.Linq;

namespace HWJY.Marketing.Stocktake;

/// <summary>
/// Pure rules over one authorized warehouse/bin/product/batch observation. The caller owns
/// authentication, the immutable task and report history, transactions and reviewer separation.
/// </summary>
public static class StockRules
{
    public static Snapshot Freeze(Plan plan, string subjectId, string orgId)
    {
        if (string.IsNullOrWhiteSpace(subjectId) || string.IsNullOrWhiteSpace(orgId))
            throw new StockFault("SCOPE", "expectedOrgId", "缺少有效主体或组织");
        if (plan == null) throw new StockFault("PLAN", "plan", "请填写盘点范围");
        if (plan.Cycle is not ("first" or "month" or "quarter" or "special"))
            throw new StockFault("CYCLE", "plan.cycle", "盘点周期无效");
        if (plan.Category is not ("finished" or "semi" or "material" or "wip" or "channel1" or "channel2" or "channel3"))
            throw new StockFault("CATEGORY", "plan.category", "盘点范围类别无效");
        if (plan.ScopeVersion != "V1")
            throw new StockFault("SCOPE_VERSION", "plan.scopeVersion", "本机清册版本为 V1");
        if (plan.Warehouse is not ("W01" or "W02" or "W03" or "W04" or "W05" or "W06"
            or "W07" or "W08" or "W09" or "W10" or "W11"))
            throw new StockFault("WAREHOUSE", "plan.warehouse", "仓库超出本机清册");
        if (plan.Bin is not ("B01" or "B02"))
            throw new StockFault("BIN", "plan.bin", "库位超出本机清册");
        if (plan.ProductCode is not ("00017" or "00018"))
            throw new StockFault("PRODUCT", "plan.productCode", "商品超出本机映射范围");
        if (plan.BatchId is not ("OLD-01" or "NEW-01" or "NO-RULE"))
            throw new StockFault("BATCH", "plan.batchId", "批次超出本机清册");
        if (!SampleCatalog.IsReference(plan.EvidenceRef))
            throw new StockFault("PLAN_EVIDENCE", "plan.evidenceRef", "请提供清册凭据 TEST-REF-01 至 TEST-REF-99");
        return SampleCatalog.Freeze(plan, subjectId, orgId);
    }

    private static bool HasBookBasis(Snapshot snapshot) =>
        snapshot.Authority is "NC" or "EAS" && snapshot.Book.HasValue
        && SampleCatalog.IsReference(snapshot.EvidenceRef) && snapshot.UnitRuleVersion != "UNAVAILABLE"
        && snapshot.OwnershipClear;

    public static CountResult Count(Plan plan, Snapshot snapshot, ReportInput input, CountResult? previous)
    {
        if (!SampleCatalog.Matches(plan, snapshot))
            throw new StockFault("SCOPE_CHANGED", "id", "清册与原始快照范围不一致，请重新核对");
        if (input?.Lines == null || input.Lines.Length is < 1 or > 200)
            throw new StockFault("LINES", "lines", "每次提交 1 至 200 行，空白不视为报零");
        if (!string.IsNullOrEmpty(input.EvidenceRef) && !SampleCatalog.IsReference(input.EvidenceRef))
            throw new StockFault("EVIDENCE", "evidenceRef", "请使用有效的实盘单样本引用");
        if (!string.IsNullOrEmpty(input.PhotoRef) && !SampleCatalog.IsReference(input.PhotoRef, "TEST-PHOTO-"))
            throw new StockFault("PHOTO", "photoRef", "请使用有效的照片样本引用");
        if (input.Reason is not (null or "" or "漏盘" or "破损" or "在途" or "复点" or "无码登记" or "凭据补正" or "补码" or "其他待核"))
            throw new StockFault("REASON", "reason", "请选择可用的核对原因");

        int batch = 0, uncoded = 0;
        var physical = new HashSet<string>(StringComparer.Ordinal);
        // Only accept complete replacement reports. No client-supplied difference, unit rule or approval.
        for (int i = 0; i < input.Lines.Length; i++)
        {
            string field = $"lines[{i}]";
            var line = input.Lines[i] ?? throw new StockFault("LINE", field, "空行不能代替报零");
            if (line.Mode is not ("code" or "batch" or "uncoded"))
                throw new StockFault("MODE", field + ".mode", "请选择逐码、批次或无码份额");
            if (line.Quantity is < 0 or > 1_000_000 || (line.Quantity == 0 && input.Lines.Length != 1)
                || (line.Mode == "code" && line.Quantity != 1))
                throw new StockFault("QUANTITY", field + ".quantity", "单行 0 至 100 万，报零须单列，逐码每行数量为 1");
            int units = SampleCatalog.Normalize(plan, snapshot, line, field);
            if (line.Mode == "code")
            {
                foreach (string id in SampleCatalog.Recognize(plan, snapshot, line, units, field))
                    if (!physical.Add(id))
                        throw new StockFault("DUPLICATE_ITEM", field + ".code", "与本次其他行实物重复，请去掉重扫或重叠包装");
            }
            else
            {
                if (!string.IsNullOrEmpty(line.Code))
                    throw new StockFault("UNEXPECTED_CODE", field + ".code", "有识别引用请按逐码上报");
                if (line.Mode == "batch") batch += units;
                else uncoded += units;
            }
            if (batch + uncoded + physical.Count > 1_000_000)
                throw new StockFault("TOTAL_LIMIT", field + ".quantity", "本机单次核验上限为 100 万瓶");
        }

        int total = physical.Count + batch + uncoded;
        if (previous != null && !physical.IsSupersetOf(previous.PhysicalIds))
            throw new StockFault("CODE_REMOVAL", "lines", "不能删除已识别实物，请先核实原单");
        bool relabel = input.Relabel || input.Reason == "补码" || (previous != null && physical.Count > previous.Coded);
        if (relabel && (previous == null || previous.Total != total || physical.Count == 0))
            throw new StockFault("RELABEL_TOTAL", "lines", "补码仅替换原有份额，须提交原总量及全部有效码");

        int? difference = HasBookBasis(snapshot) ? total - snapshot.Book : null;
        bool changed = previous != null && (total != previous.Total || previous.Coded != physical.Count
            || previous.Batch != batch || previous.Uncoded != uncoded);
        // A replacement is still a correction when it repeats the last incomplete submission.
        // Legacy history has no flag. Retain its unresolved reason requirement without rewriting it.
        const string reasonDue = "待补差异或补正原因";
        const string reasonPending = "原因待核实";
        bool correction = changed || previous != null && (plan.Cycle != "first" || previous.IsCorrection ||
            previous.Alerts.Contains(reasonDue) || previous.Alerts.Contains(reasonPending));
        List<string> alerts = [];
        bool needsEvidence = plan.Cycle == "first" || total == 0 || difference != 0 || correction
            || !snapshot.OwnershipClear || uncoded > 0 || relabel;
        if (needsEvidence && !SampleCatalog.IsReference(input.EvidenceRef))
            alerts.Add("待补实盘凭据，照片不能代替凭据");
        if ((correction || difference != 0 || !snapshot.OwnershipClear) && string.IsNullOrEmpty(input.Reason))
            alerts.Add(reasonDue);
        if (input.Reason == "其他待核") alerts.Add(reasonPending);
        return new(total, physical.Count, batch, uncoded, difference, physical.Order(StringComparer.Ordinal).ToArray(), alerts.ToArray())
        {
            IsCorrection = correction
        };
    }

    public static Reconciliation Compare(Plan plan, Snapshot snapshot, CountResult? count, bool approved)
    {
        if (!SampleCatalog.Matches(plan, snapshot))
            return new(null, null, null, false, ["清册与快照范围不同，不可对账"]);
        List<string> errors = [.. snapshot.Alerts];
        if (snapshot.Authority is not ("NC" or "EAS") || snapshot.Book == null) errors.Add("财务权威来源待核");
        if (!SampleCatalog.IsReference(snapshot.EvidenceRef)) errors.Add("账面凭据缺失");
        if (!snapshot.OwnershipClear) errors.Add("实物归属冲突");
        if (!snapshot.RightsCleared) errors.Add("未清权益清单待核");
        if (snapshot.Nanda == null) errors.Add("南大存量缺失");
        if (snapshot.EtsComparable == null && snapshot.Alerts.All(a => !a.StartsWith("ETS", StringComparison.Ordinal)))
            errors.Add("ETS 缺少同范围可比较量");
        if (snapshot.SourceStatus != "Verified" && errors.Count == 0) errors.Add("来源状态待核");
        bool validBase = HasBookBasis(snapshot);
        int? nandaGap = validBase ? snapshot.Nanda - snapshot.Book : null;
        int? etsGap = validBase ? snapshot.EtsComparable - snapshot.Book : null;
        if (nandaGap.HasValue && nandaGap != 0) errors.Add("南大与财务差异待核");
        if (etsGap.HasValue && etsGap != 0) errors.Add("ETS 可比量与财务差异待核");

        if (count == null) errors.Add("尚未上报，不能按零采用");
        else
        {
            errors.AddRange(count.Alerts);
            if (!approved) errors.Add(count.Difference != 0 ? "账实差异尚未核准" : "实盘尚未核准");
        }
        if (plan.Cycle != "first")
            errors.Add(approved && count?.Difference is > 0 or < 0
                ? "常态差异待交接，不导期初" : "常态盘点不导期初");

        // A read-only observation. Never substitute the approved count for the original book balance.
        int? after = validBase ? snapshot.Book + snapshot.Received - snapshot.Shipped : null;
        return new(after, nandaGap, etsGap, errors.Count == 0, errors.Distinct(StringComparer.Ordinal).ToArray());
    }
}
