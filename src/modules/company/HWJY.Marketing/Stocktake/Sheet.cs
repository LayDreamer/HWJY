namespace HWJY.Marketing.Stocktake;

internal sealed class Sheet
{
    public required long Id { get; init; }
    public required long Owner { get; init; }
    public required Plan Plan { get; init; }
    public required Snapshot Snapshot { get; init; }
    public int Revision { get; set; }
    public string Status { get; set; } = "unreported";
    public long Reporter { get; set; }
    public long Finance { get; set; }
    public CountResult? Count { get; set; }
    public int? Approved { get; set; }
    public int? ApprovedVersion { get; set; }
    public string? BatchKey { get; set; }
    public string? LastReport { get; set; }
    public bool Duplicate { get; init; }
    public bool CanReport => Status is "unreported" or "returned" or "accepted" || (Status=="approved" && Plan.Cycle!="first");
    public string Coverage => Plan.Bin == "B02" ? "outside" : Duplicate ? "duplicate" : Count == null ? "missing" :
        Status != "approved" || Snapshot.Alerts.Length != 0 ? "pending" : "included";
    public Reconciliation Compare()
    {
        var comparison = StockRules.Compare(Plan,Snapshot,Count,Status=="approved");
        if (Coverage is not ("outside" or "duplicate")) return comparison;
        string reason = Duplicate ? "首盘范围已登记，重复行隔离" : "库位不在核准清册内";
        return comparison with { Eligible=false, Errors=[..comparison.Errors,reason] };
    }

    public TaskView View(Access access) => new(Id.ToString(),Revision,Status,Plan.Category.StartsWith("channel",StringComparison.Ordinal)
        ? "渠道责任人" : "仓储责任人",Plan,Snapshot,Count,Approved,ApprovedVersion,Compare(),Coverage,access.Actions(this));

    public void Apply(Access actor, object input)
    {
        switch(input)
        {
            case ReportInput report:
                if (!CanReport) throw new StockFault("Frozen","id","核差中或首盘已冻结，不能继续上报");
                var result = StockRules.Count(Plan,Snapshot,report,Count);
                var fingerprint = Store.Hash(Session.Json(new { report.Lines,report.Reason,report.EvidenceRef,report.PhotoRef }));
                if (LastReport == fingerprint && Status != "returned")
                    throw new StockFault("Repeat","lines","与已受理上报一致，请查询原单");
                Count = result;
                LastReport = fingerprint;
                Status = result.Alerts.Length == 0 ? "accepted" : "returned";
                Reporter = actor.User;
                Finance = 0;
                break;
            case ReviewInput review:
                if (actor.User == Reporter || actor.User == Owner || actor.User == Finance)
                    throw new StockFault("Self","decision","本人、责任人或同一复核人须回避");
                if (!actor.Actions(this).Contains(review.Decision) || review.Decision is not ("finance" or "approve" or "return"))
                    throw new StockFault("Review","decision","岗位或复核顺序不匹配");
                if (!SampleCatalog.IsReference(review.EvidenceRef))
                    throw new StockFault("Evidence","evidenceRef","请提供样本核实凭据");
                if (review.Reason is not ("漏盘" or "破损" or "在途" or "复点" or "无码登记" or "凭据补正" or "补码" or "其他待核")
                    || review.Reason == "其他待核" && review.Decision != "return")
                    throw new StockFault("Reason","reason","请选择核实原因，未核项只能退回");
                if (review.Decision == "return")
                {
                    Status = "returned";
                    Finance = 0;
                    break;
                }
                if (Count == null || Count.Alerts.Length > 0 || Snapshot.Book == null || !Snapshot.OwnershipClear ||
                    !SampleCatalog.IsReference(Snapshot.EvidenceRef) || Coverage is "outside" or "duplicate")
                    throw new StockFault("Pending","snapshot","清册、归属或权威凭据有缺项，只可退回");
                if (review.Decision == "finance")
                {
                    Finance = actor.User;
                    Status = "checked";
                }
                else
                {
                    if (Finance == 0) throw new StockFault("Review","decision","请先完成独立财务核差");
                    Approved = Count.Total;
                    ApprovedVersion = Revision + 1;
                    Status = "approved";
                }
                break;
            case CheckInput:
                if (Plan.Cycle != "first") throw new StockFault("Cycle","id","常态盘点只作核对与交接");
                BatchKey = Store.Hash($"v1/{Id}/{ApprovedVersion ?? Revision}/{Snapshot.ScopeKey}/{Status}");
                return;
        }
        BatchKey = null;
    }

    public HistoryView History(Access actor,object input)
    {
        var now = DateTime.UtcNow.ToString("O");
        var (action, reason, evidence) = input switch
        {
            ReportInput x => (x.Relabel ? "relabel":"report",x.Reason,x.EvidenceRef),
            ReviewInput x => (x.Decision,x.Reason,x.EvidenceRef),
            CreateInput x => ("create","",x.Plan.EvidenceRef),
            _ => ("precheck","","")
        };
        var report = input as ReportInput;
        return new(Revision,action,actor.Duty,now,Status,reason ?? "",evidence ?? "",report?.PhotoRef,
            report?.Lines,Count,BatchKey,input is CheckInput or ReviewInput ? Compare() : null);
    }
}
