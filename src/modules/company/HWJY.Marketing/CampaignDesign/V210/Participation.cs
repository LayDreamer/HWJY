using HWJY.Marketing.Contracts;
using HWJY.Marketing.Engagement;
using static HWJY.Marketing.CampaignDesign.Rules.CampaignPolicy;

namespace HWJY.Marketing.CampaignDesign;

internal sealed partial class DesignStore
{
    // Only called while holding the campaign head lock, shared with pause/terminate.
    string Enter(CampaignCard h,CampaignRequest q)
    {
        var p=h.Plan;
        Version210(h.Kind=="campaign" && h.Phase=="执行中");
        var item=p.Item!;
        var id=Id(h.Id);
        var ticket=q.Ticket.Split(':');
        Require(ticket.Length==2 && ticket[0] is "cap" or "body" && ticket[1].Length>=5,"无效码");
        var member=Members.SingleOrDefault(m=>m.Id==q.Member)??throw Invalid("未绑定会员");
        var person=EngagementService.Hash(org+"|"+member.Id);
        var proof=Read("""
            SELECT product,batch,region,dealer,shop,origin,verdict,physical FROM mkt_210_evidence
            WHERE org=@p0 AND physical=@p1 FOR SHARE
            """,r=>new {Product=Number(r,0),Batch=r.GetString(1),Region=r.GetString(2),Dealer=r.GetString(3),
            Shop=r.GetString(4),Origin=r.GetString(5),Status=r.GetString(6),Physical=r.GetString(7)},org,ticket[1])
            .SingleOrDefault()??throw Invalid("无效码");
        Require(Eligible(proof.Status,proof.Origin,p.Legacy),"实物异常或旧码未授权");
        var duplicate=Read("SELECT seq FROM mkt_210_fact WHERE org=@p0 AND physical=@p1",r=>true,org,proof.Physical).Any();
        var usage=Read("""
            SELECT COUNT(*),COUNT(NULLIF(prize,'miss')) FROM mkt_210_fact WHERE id=@p0 AND member=@p1
            AND (@p2='活动期' OR created>=DATE(UTC_TIMESTAMP()+INTERVAL 8 HOUR)-INTERVAL 8 HOUR)
            """,r=>(Entries:r.GetInt32(0),Wins:r.GetInt32(1)),id,person,p.Period).Single();
        var totals=Summary(h).Totals;
        int offset=totals.Participants;
        // Synthetic fixed order. One slot is either a single prize or a miss.
        DesignPrize? prize=null;
        foreach(var option in p.Prizes)
        {
            if(offset<option.Count){prize=option;break;}
            offset-=option.Count;
        }
        int cents=prize?.PriceCents??0;
        string[] ranks=["普通","银卡","金卡"];
        var decision=Decide(p,new(h.Phase,proof.Status,duplicate,proof.Product==item.Product && item.Batch==proof.Batch,
            proof.Region==p.Region,proof.Shop==p.Shop && proof.Dealer==p.Dealer,
            Array.IndexOf(ranks,member.Grade)>=Array.IndexOf(ranks,p.Grade),usage.Entries,usage.Wins,0,
            totals.Participants,totals.Occupied,prize!=null,cents));
        Require(decision=="通过",decision);
        Write("""
            INSERT INTO mkt_210_fact(org,id,rev,physical,member,entry,prize,cents,quantity,created)
            VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,UTC_TIMESTAMP(6))
            """,org,id,h.Rev,proof.Physical,person,ticket[0],prize?.Kind??"miss",cents,prize?.Value??0);
        return "HY"+Read("SELECT LAST_INSERT_ID()",r=>Number(r,0)).Single();
    }
    string Fulfill210(CampaignCard h,CampaignRequest q)
    {
        Require(q.Fact.StartsWith("HY",StringComparison.Ordinal),"缺少参与编号");
        var seq=Id(q.Fact[2..]);
        var f=Read("SELECT f.member,f.prize,c.fact,d.fact,p.fact,b.verdict,f.created "+FactJoin+" AND f.id=@p1 AND f.seq=@p2",
            r=>new{Member=r.GetString(0),Prize=r.GetString(1),Claimed=!r.IsDBNull(2),Redeemed=!r.IsDBNull(3),
                Paid=!r.IsDBNull(4),Status=r.GetString(5),Created=r.GetDateTime(6)},org,Id(h.Id),seq).SingleOrDefault()??throw Denied();
        Require(f.Status=="正常" && f.Prize!="miss","不具备模拟履约资格");
        Version210(q.Op switch{"claim"=>!f.Claimed,"redeem"=>f.Claimed&&!f.Redeemed,"pay"=>f.Redeemed&&!f.Paid,_=>false});
        if(q.Op=="claim")
        {
            var used=Read("""
                SELECT COUNT(*) FROM mkt_210_fulfillment c JOIN mkt_210_fact f ON c.fact=f.seq
                WHERE f.id=@p0 AND f.member=@p1 AND c.op='claim'
                AND (@p2='活动期' OR c.created>=DATE(UTC_TIMESTAMP()+INTERVAL 8 HOUR)-INTERVAL 8 HOUR)
                """,r=>r.GetInt32(0),Id(h.Id),f.Member,h.Plan.Period).Single();
            Require(Claim(h.Plan,used)=="通过","超领取上限");
        }
        if(q.Op!="pay")Require(f.Created.AddDays(h.Plan.Offer.Days)>DateTime.UtcNow,"奖励已过期");
        Write("INSERT INTO mkt_210_fulfillment VALUES(@p0,@p1,UTC_TIMESTAMP(6))",seq,q.Op);
        return q.Fact;
    }
}
