using HWJY.Marketing.Contracts;
using HWJY.Marketing.Engagement;
using static HWJY.Marketing.Stocktake.Session;

namespace HWJY.Marketing.Stocktake;

internal sealed partial class ChannelStore
{
    internal static bool Reserved(string? doc)=>doc is {Length:32} && doc.StartsWith("ML-",StringComparison.Ordinal)
        && doc.AsSpan(3).IndexOfAnyExcept("0123456789ABCDEF")<0;
    internal static string LineDoc(long org,long subject,string order,string line)=>
        "ML-"+Store.Hash(Json(new {org,subject,order,line}))[..29];

    internal static bool Follows(string action,string origin)=>action switch
    {
        "ship"=>origin is "opening" or "back" or "reverse",
        "receive" or "refuse" or "reverse"=>origin=="ship",
        "back"=>origin=="refuse",
        "sale"=>origin is "receive" or "return",
        "return" or "open"=>origin=="sale",
        _=>false
    };

    private record Basis(string Rule,int Points,int Rebate,int Used,bool Claimed);

    // Party locks acquired by Write cover the entire document. Every child event and
    // its Outbox entry use the caller's session. No inner commit or partial receipt.
    private ChannelReceipt Batch(Movement order,string request,string digest)
    {
        if(!Multi || actor.Duty!="owner" || !actor.Grants.Contains("detail")) throw Access.Denied();
        var lines=order.Lines!;
        if(!Valid(order.Doc) || Reserved(order.Doc) || lines.Length is <1 or >50 ||
            lines.Any(l=>l==null || !Valid(l.Line) || l.Aliases==null) ||
            lines.DistinctBy(l=>l.Line).Count()!=lines.Length ||
            order.TaskId!="" || order.Version!=0 || order.RefDoc!="" || order.Aliases is not { Length:0 } ||
            order.Kind=="sale" && order.Buyer==null)
            throw Invalid("请填写唯一行号、实物、销售购买人及逐行原单");
        if(lines.Any(l=>l.Aliases.Length>100) || lines.Sum(l=>l.Aliases.Length)>500)
            throw Invalid("单行至多 100 码，每单至多 500 码");
        var previous=db.Read("SELECT Digest,Qty FROM mkt_m03_order WHERE RequestKey=@p0",
            r=>(Digest:r.GetString(0),Qty:r.GetInt32(1)),request).SingleOrDefault();
        if(previous.Digest!=null)
            return previous.Digest==digest?new(order.Doc,previous.Qty):throw Conflict("同请求号内容变化");
        if(db.Read("SELECT 1 FROM mkt_ch_event WHERE "+ScopeSql+" AND (Doc=@p2 OR RequestKey=@p3)",
            r=>true,Org,Subject,order.Doc,request).Any() ||
            db.Read("SELECT 1 FROM mkt_m03_order WHERE "+ScopeSql+" AND OrderNo=@p2",
                r=>true,Org,Subject,order.Doc).Any()) throw Conflict("单号或请求已占用");

        int qty=0;
        foreach(var line in lines)
        {
            var task=CheckTask(line.TaskId);
            if(task.Plan.Dealer==null || task.Plan.Shop==null) throw Conflict("请使用关联渠道的核准首盘");
            string original="";
            if(order.Kind=="opening")
            {
                if(line.RefOrder!="" || line.RefLine!="") throw Invalid("期初无需原单");
            }
            else
            {
                if(!Valid(line.RefOrder) || !Valid(line.RefLine) || line.RefOrder==order.Doc)
                    throw Invalid("请核实原单和原行");
                var source=db.Read("""
                    SELECT e.Kind,e.Doc,e.TaskId FROM mkt_m03_line l JOIN mkt_ch_event e USING(OrgId,SubjectId,Doc)
                    WHERE l.OrgId=@p0 AND l.SubjectId=@p1 AND l.OrderNo=@p2 AND l.LineId=@p3 FOR SHARE
                    """,r=>(Kind:r.GetString(0),Doc:r.GetString(1),Task:r.GetInt64(2)),Org,Subject,line.RefOrder,line.RefLine).SingleOrDefault();
                if(source.Task!=task.Id || !Follows(order.Kind,source.Kind)) throw Conflict("原单行、商品批次或前序动作不符");
                original=source.Doc;
            }

            Basis? basis=null;
            if(order.Kind=="sale")
            {
                basis=db.Read("SELECT RuleVersion,Points,Rebate,Used,Claimed FROM mkt_m03_trial_rule WHERE "+
                    ScopeSql+" AND Product=@p2 FOR SHARE",r=>new Basis(r.GetString(0),r.GetInt32(1),r.GetInt32(2),
                    r.GetInt32(3),r.GetBoolean(4)),Org,Subject,task.Plan.ProductCode).SingleOrDefault();
                // No approved basis never blocks stock processing. Mark it explicitly for human review.
                basis??=new("PENDING",0,0,0,false);
            }
            string doc=LineDoc(Org,Subject,order.Doc,line.Line);
            var child=order with { Doc=doc,Version=line.Version,TaskId=line.TaskId,RefDoc=original,Aliases=line.Aliases,Lines=null };
            var childKey=new Guid(Convert.FromHexString(Store.Hash(request+"/"+line.Line)[..32])).ToString("D");
            var posted=new ChannelStore(db,actor,childKey,"order-line",append).Write(child,true,line.Standard);
            qty+=posted.Quantity;
            db.Write("""
                INSERT INTO mkt_m03_line(OrgId,SubjectId,OrderNo,LineId,Doc,RefOrder,RefLine,Warehouse,Bin,Basis)
                VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9)
                """,Org,Subject,order.Doc,line.Line,doc,line.RefOrder,line.RefLine,task.Plan.Warehouse,task.Plan.Bin,
                basis==null?null:Json(basis));
        }
        db.Write("""
            INSERT INTO mkt_m03_order(OrgId,SubjectId,OrderNo,RequestKey,Digest,ActorId,Qty,Kind)
            VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7)
            """,Org,Subject,order.Doc,request,digest,actor.User,qty,order.Kind);
        return new(order.Doc,qty);
    }

    private static TrialBalance Calculate(OrderLine sale,Basis basis,OrderLine[] returns,string[] opened)
    {
        var terms=new OrderTerms("",long.Parse(sale.Org),sale.Subject,sale.Dealer,sale.Store,sale.Region,
            sale.Product,sale.Batch,sale.Mapping,sale.Packaging,sale.UnitRule,sale.StandardId,"");
        return ReturnReview.Calculate(terms,new(sale,default,sale.Original,returns,opened),
            basis.Points,basis.Rebate,basis.Used,basis.Rule);
    }

    // One immutable contribution for each delivered return. It can arrive before sale projection.
    // The authoritative original sale always precedes the return in the transactional event log.
    internal static void ProjectReturn(Session db,StockFact fact,string eventId)
    {
        if(fact.NetSale>=0) return;
        var pair=db.Read("""
            SELECT r.Detail,s.Detail,l.Basis FROM mkt_ch_event r
            JOIN mkt_ch_event s ON s.OrgId=r.OrgId AND s.SubjectId=r.SubjectId AND s.Doc=r.RefDoc
            JOIN mkt_m03_line l ON l.OrgId=s.OrgId AND l.SubjectId=s.SubjectId AND l.Doc=s.Doc
            WHERE r.OrgId=@p0 AND r.SubjectId=@p1 AND r.Doc=@p2 AND r.Kind='return'
            AND r.TaskId=@p3 AND r.Qty=@p4 AND s.Kind='sale' AND s.TaskId=r.TaskId
            """,r=>(Row:Decode<OrderLine>(r.GetString(0)),Sale:Decode<OrderLine>(r.GetString(1)),Basis:Decode<Basis>(r.GetString(2))),
            fact.OrgId,fact.SubjectId,fact.Doc,fact.TaskId,-fact.NetSale).Single();
        var trial=Calculate(pair.Sale,pair.Basis,[pair.Row],[]);
        db.Write("""
            INSERT INTO mkt_m03_return_review(OrgId,SubjectId,Doc,SaleDoc,EventId,RuleVersion,Trial)
            VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6)
            """,fact.OrgId,fact.SubjectId,fact.Doc,pair.Sale.Doc,eventId,pair.Basis.Rule,
            Json(new { trial,pair.Basis.Claimed,actualDebit=0 }));
    }

    private (LineTrial Trial,int Opened) Review(OrderLine sale,Basis basis)
    {
        var facts=db.Read("""
            SELECT e.Detail,r.EventId FROM mkt_ch_event e LEFT JOIN mkt_m03_return_review r USING(OrgId,SubjectId,Doc)
            WHERE e.OrgId=@p0 AND e.SubjectId=@p1 AND e.RefDoc=@p2 AND e.Kind IN ('return','open')
            """,r=>(Line:Decode<OrderLine>(r.GetString(0)),Posted:!r.IsDBNull(1)),Org,Subject,sale.Doc);
        var returns=facts.Where(x=>x.Line.Kind=="return").ToArray();
        var trial=Calculate(sale,basis,returns.Select(x=>x.Line).ToArray(),
            facts.Where(x=>x.Line.Kind=="open").SelectMany(x=>x.Line.Physical).ToArray());
        int posted=returns.Where(x=>x.Posted).Sum(x=>x.Line.Physical.Length);
        var state=basis.Rule=="PENDING"?"MissingBasis":posted!=trial.Returned?"DeliveryPending":trial.State;
        return (new(basis.Rule,state,trial.Returned,trial.Denominator,trial.PointsNumerator,trial.RebateNumerator,
            basis.Used,basis.Claimed,trial.PointsNumerator%trial.Denominator!=0 ||
            trial.RebateNumerator%trial.Denominator!=0,posted),facts.Where(x=>x.Line.Kind=="open").Sum(x=>x.Line.Physical.Length));
    }

    private ChannelPage Orders(ChannelQuery q)
    {
        if(!Multi || Restricted || !actor.Grants.Contains("detail")) throw Access.Denied();
        if(q.Line!="" && (!Valid(q.Line) || !Valid(q.Order)) || q.Product!="" && !Valid(q.Product) ||
           q.Mode is not ("" or "order" or "line" or "bottle") || q.Mode!="" && !Valid(q.Order) ||
           !string.IsNullOrEmpty(q.Order) && !Valid(q.Order) ||
           !string.IsNullOrEmpty(q.Bottle) && (q.Bottle.Length!=64 || !q.Bottle.All(char.IsAsciiHexDigit)))
            throw Invalid("请使用准确单号或完整实物摘要");
        const string where="""
             FROM mkt_m03_line l JOIN mkt_ch_event e USING(OrgId,SubjectId,Doc)
             WHERE l.OrgId=@p0 AND l.SubjectId=@p1 AND (@p2='' OR (l.OrderNo=@p2 AND (@p6='' OR l.LineId=@p6))
                OR (l.RefOrder=@p2 AND (@p6='' OR l.RefLine=@p6)))
             AND (@p7='' OR e.Detail->>'$.Product'=@p7)
             AND (@p3='' OR JSON_CONTAINS(e.Detail,JSON_QUOTE(@p3),'$.Physical'))
            """;
        object[] args=[Org,Subject,q.Order??"",q.Bottle?.ToUpperInvariant()??"",q.Size,(q.Page-1)*q.Size,q.Line,q.Product];
        int count=db.Read("SELECT COUNT(*) "+where,r=>r.GetInt32(0),args).Single();
        var raw=db.Read("""
            SELECT l.OrderNo,l.LineId,l.RefOrder,l.RefLine,l.Warehouse,l.Bin,e.Party,e.Peer,e.ActorId,e.AtUtc,e.Detail,l.Basis
            """+" "+where+" ORDER BY e.Seq DESC LIMIT @p4 OFFSET @p5",
            r=>(Detail:new OrderDetail(r.GetString(0),r.GetString(1),"","",r.GetString(2),r.GetString(3),"",0,
                r.GetString(4),r.GetString(5),"","","","","",r.GetString(6),r.GetString(7),[],r.GetInt64(8).ToString(),
                r.GetDateTime(9).ToString("yyyy-MM-dd HH:mm:ss'Z'"),null),Line:Decode<OrderLine>(r.GetString(10)),
                Basis:r.IsDBNull(11)?null:Decode<Basis>(r.GetString(11))),args);
        var rows=raw.Select(x=>{
            var (trial,opened)=x.Basis==null?(null,0):Review(x.Line,x.Basis);
            return x.Detail with { Doc=x.Line.Doc,Kind=x.Line.Kind,TaskId=x.Line.Task,Version=x.Line.Version,
            Product=x.Line.Product,Batch=x.Line.Batch,Packaging=x.Line.Packaging,UnitRule=x.Line.UnitRule,Unit=x.Line.Unit,
            Physical=x.Line.Physical,Trial=trial,Dealer=x.Line.Dealer,Store=x.Line.Store,Mapping=x.Line.Mapping,
            StandardId=x.Line.StandardId,Evidence=x.Line.Evidence,
            Available=trial==null?0:trial.Denominator-trial.Returned-opened,
            ReviewReason=trial==null?null:opened>0?"OpenedReview":trial.Claimed && trial.Returned>0?"ClaimedReview":trial.State };
        }).ToArray();
        return new(0,[],[],[],null){Lines=rows,LineCount=count,Preview=Valid(q.Order)?Preview(q):null};
    }
}