using HWJY.Marketing.Contracts;
using static HWJY.Marketing.Stocktake.Session;

namespace HWJY.Marketing.Stocktake;

internal sealed partial class ChannelStore
{
    private sealed record Adjustment(string Original,string Action,string Reason,string Evidence,
        string Opening,int Version,int Book,int Counted,int Difference,int Posted=0);

    // The approved opening already reflects the physical count. Posting the variance
    // again would double count it. A reviewer can only attest to the discrepancy.
    private Adjustment Variance(Sheet task,ChannelNote note)
    {
        var request=note.Variance!;
        bool submit=request.Action=="request";
        if(!Multi || !actor.Grants.Contains("detail") || actor.Duty!=(submit?"owner":"region"))
            throw Access.Denied();
        if(request.Action is not ("request" or "approve" or "reject") ||
           note.Scan.Source!="A05" || note.Scan.Alias!="" || note.Scan.Unit!="瓶" ||
           !SampleCatalog.IsReference(note.Evidence) || note.Reason is not ("盘盈" or "盘亏" or "复核一致" or "依据不足"))
            throw Invalid("请核实调整凭据和复核意见");
        if(task.Status!="approved" || task.ApprovedVersion is not int version || task.Approved is not int counted ||
           task.Snapshot.Book is not int book || task.Count?.Difference!=counted-book || counted==book)
            throw Conflict("缺少已核准的盘点差异");
        var opening=db.Read(EventSql+" AND Kind='opening' AND TaskId=@p2 FOR SHARE",r=>Event(r,false),
            Org,Subject,task.Id).SingleOrDefault();
        if(opening==null || opening.Quantity!=counted) throw Conflict("期初与核准实盘不符");
        var history=db.Read(EventSql+" AND Kind='note' AND TaskId=@p2 AND RefDoc<>'' ORDER BY Seq FOR SHARE",
            r=>Event(r,true),Org,Subject,task.Id);
        var last=history.LastOrDefault();
        if(submit)
        {
            if(request.Original!=opening.Doc || note.Reason!=(counted>book?"盘盈":"盘亏") ||
               last!=null && Decode<Adjustment>(last.Detail!).Action!="reject")
                throw Conflict("请核实期初事件号、差异方向或已有调整申请");
        }
        else if(last==null || last.Doc!=request.Original || last.ActorId==actor.User.ToString() ||
                note.Reason!=(request.Action=="approve"?"复核一致":"依据不足") ||
                Decode<Adjustment>(last.Detail!) is not {Action:"request"} prior ||
                prior.Opening!=opening.Doc || prior.Version!=version || prior.Difference!=counted-book)
            throw Conflict("缺少对应待审调整单，或复核身份、版本不符");
        return new(request.Original,request.Action,note.Reason,note.Evidence,opening.Doc,version,book,counted,counted-book);
    }

    // Called after the scoped party locks and before any stock write. A previous return
    // remains counted against this sale even if the bottle was sold again.
    private void ValidateReturn(Sheet t,Movement m,string[] ids,StandardCheck? check)
    {
        var original=db.Read("""
            SELECT Qty,Detail FROM mkt_ch_event WHERE OrgId=@p0 AND SubjectId=@p1
            AND Doc=@p2 AND Kind='sale' AND TaskId=@p3 AND Party=@p4 FOR SHARE
            """,r=>(Qty:r.GetInt32(0),Line:Decode<OrderLine>(r.GetString(1))),Org,Subject,m.RefDoc,t.Id,m.Party).SingleOrDefault();
        var sale=original.Line;
        if(sale==null || sale.Org!=Org.ToString() || sale.Subject!=Subject.ToString() || sale.Task!=m.TaskId ||
           sale.Doc!=m.RefDoc || sale.Version!=m.Version || sale.Product!=t.Plan.ProductCode || sale.Batch!=t.Plan.BatchId ||
           sale.Mapping!=t.Snapshot.MappingVersion || sale.Packaging!=t.Snapshot.RelationVersion ||
           sale.StandardId!=t.Snapshot.ProductId || sale.UnitRule!=t.Snapshot.UnitRuleVersion ||
           sale.Store!=m.Party || sale.Dealer!=t.Plan.Dealer || sale.Unit!=t.Snapshot.StandardUnit)
            throw Conflict("原单、单位或包装凭证已变化，转人工核对");
        var used=db.Read("""
            SELECT Qty,Detail FROM mkt_ch_event WHERE OrgId=@p0 AND SubjectId=@p1
            AND RefDoc=@p2 AND Kind IN ('return','open') FOR SHARE
            """,r=>(Qty:r.GetInt32(0),Line:Decode<OrderLine>(r.GetString(1))),Org,Subject,m.RefDoc);
        CheckRemaining(sale,original.Qty,used,ids.Select(Store.Hash).ToArray(),check);
    }

    internal static void CheckRemaining(OrderLine sale,int sold,IEnumerable<(int Qty,OrderLine Line)> history,
        string[] requested,StandardCheck? check)
    {
        var remaining=sale.Physical.ToHashSet(StringComparer.Ordinal);
        if(sale.Kind!="sale" || sale.Unit!="瓶" || sold<=0 || sold!=remaining.Count || sale.Physical.Length!=sold ||
           string.IsNullOrWhiteSpace(sale.UnitRule) || sale.UnitRule=="UNAVAILABLE" || string.IsNullOrWhiteSpace(sale.StandardId) ||
           string.IsNullOrWhiteSpace(sale.Mapping) || string.IsNullOrWhiteSpace(sale.Packaging) ||
           string.IsNullOrWhiteSpace(sale.Evidence) || requested.Length==0 ||
           check!=null && (check.Rule!=sale.UnitRule || check.ProductId!=sale.StandardId || check.Bottles!=requested.Length))
            throw Conflict("缺少可信的销售时标准数量或换算凭证");
        foreach(var (qty,row) in history)
            if(row.Original!=sale.Doc || row.Kind is not ("open" or "return") || row.Task!=sale.Task ||
               row.Org!=sale.Org || row.Subject!=sale.Subject || row.Version!=sale.Version || row.Product!=sale.Product ||
               row.UnitRule!=sale.UnitRule || row.StandardId!=sale.StandardId || row.Unit!=sale.Unit ||
               row.Mapping!=sale.Mapping || row.Packaging!=sale.Packaging || row.Batch!=sale.Batch ||
               qty<=0 || row.Physical.Length!=qty || row.Physical.Any(id=>!remaining.Remove(id)))
                throw Conflict("原行历史不一致，转人工核对");
        if(requested.Length>remaining.Count || requested.Any(id=>!remaining.Remove(id)))
            throw Conflict("超过原行可退量，或含已开瓶、已退及非原单实物");
    }

    // One SQL snapshot, independent of pagination. Exclude unposted sales and resales.
    private EligibilityPreview Preview(ChannelQuery q)
    {
        var counts=db.Read("""
            SELECT l.LineId,COUNT(*) FROM mkt_m03_line l
            JOIN mkt_ch_event e USING(OrgId,SubjectId,Doc)
            JOIN mkt_ch_fact f USING(OrgId,SubjectId,Doc,TaskId)
            JOIN mkt_ch_event p ON p.OrgId=l.OrgId AND p.SubjectId=l.SubjectId AND p.Doc=e.RefDoc
            JOIN mkt_ch_item i ON i.OrgId=l.OrgId AND i.SubjectId=l.SubjectId AND i.LastDoc=e.Doc AND i.TaskId=e.TaskId
            WHERE l.OrgId=@p0 AND l.SubjectId=@p1 AND l.OrderNo=@p2 AND e.Kind='sale' AND p.Kind='receive'
            AND f.NetSale=e.Qty AND i.State='sold' AND (@p3='' OR l.LineId=@p3)
            AND (@p4='' OR e.Detail->>'$.Product'=@p4) AND (@p5='' OR UPPER(SHA2(i.Physical,256))=@p5)
            GROUP BY l.LineId
            """,r=>r.GetInt32(1),Org,Subject,q.Order,q.Line,q.Product,q.Bottle?.ToUpperInvariant()??"");
        return Estimate(counts,q.Mode);
    }

    internal static EligibilityPreview Estimate(IEnumerable<int> counts,string mode)
    {
        var active=counts.Where(n=>n>0).ToArray();
        int lines=active.Length,orders=Math.Min(1,lines),bottles=active.Sum();
        return new(orders,lines,bottles,mode,mode switch {
            "order"=>orders,"line"=>lines,"bottle"=>bottles,_=>(int?)null
        },"PendingReview");
    }
}
