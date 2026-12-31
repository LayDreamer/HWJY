using System.Globalization;

namespace HWJY.Marketing.Engagement;

internal sealed partial class Session
{
    internal Reply Reward(Command c,string payment)
    {
        var reward=Rows("""
            SELECT r.kind,r.state,r.cents,e.campaign,e.revision,e.member,r.voucher,r.request_id
            FROM mkt02_reward r JOIN mkt02_entry e ON e.id=r.id WHERE r.id=@p0 FOR UPDATE OF r
            """,r=>new {Kind=r.GetString(0),State=r.GetString(1),Cents=r.GetInt32(2),Campaign=r.GetInt64(3).ToString(CultureInfo.InvariantCulture),
                Rev=r.GetInt32(4),Member=r.GetString(5),Voucher=r.IsDBNull(6)?"":r.GetString(6),Request=r.IsDBNull(7)?"":r.GetString(7)},c.Id)
            .SingleOrDefault()??throw new Refusal("Denied");
        if(terms!=null && c.Op is "claim" or "redeem")
            Require(Scalar("""
                SELECT COUNT(*) FROM mkt_link_review h JOIN mkt02_entry e ON h.sale=e.order_no
                WHERE e.id=@p0 AND JSON_CONTAINS(h.return_lines,JSON_QUOTE(e.physical),'$.Physical') FOR SHARE
                """,c.Id)=="0","FrozenReview");
        var config=Version(reward.Campaign,reward.Rev);
        var now=Now;
        var state=reward.State;
        switch(c.Op)
        {
            case "claim":
                Require(Self()==reward.Member,"Denied");
                Require(state=="won","AlreadyClaimed");
                Require(now>=Time(config.ClaimStart) && now<Time(config.ClaimEnd),"Expired");
                if(reward.Kind=="cash")
                {
                    // Queue an application. In the isolated adapter no external submit is possible.
                    Sql("UPDATE mkt02_reward SET state='unknown',claimed=UTC_TIMESTAMP(6),request_id=id WHERE id=@p0",c.Id);
                    return new("Unknown",c.Id,reward.Rev);
                }
                if(reward.Kind=="points")
                {
                    var points=int.Parse(Scalar("SELECT bonus FROM mkt02_terms WHERE campaign=@p0 AND revision=@p1",reward.Campaign,reward.Rev));
                    Post(reward.Member,c.Id,"points",points,0,0,0,$"campaign {reward.Campaign} v{reward.Rev}");
                    Sql("UPDATE mkt02_reward SET claimed=UTC_TIMESTAMP(6) WHERE id=@p0",c.Id);
                    state="confirmed";
                    break;
                }
                var voucher=NewId();
                Sql("UPDATE mkt02_reward SET state='claimed',claimed=UTC_TIMESTAMP(6),voucher=@p0 WHERE id=@p1",voucher,c.Id);
                return new("Claimed",c.Id,reward.Rev,voucher);
            case "redeem":
                Require(actor.Person==config.RedeemStore && reward.Voucher!="" && reward.Voucher==c.Value,"Denied");
                Require(state=="claimed","NotRedeemable");
                Require(now>=Time(config.RedeemStart) && now<Time(config.RedeemEnd),"Expired");
                state="redeemed";
                break;
            case "query":
                Require(state=="unknown" && reward.Kind=="cash" && reward.Request==c.Id,"NoPendingRequest");
                if(payment is not ("confirmed" or "failed")) return new("Unknown",c.Id);
                state=payment;
                break;
            case "void":
                Require(state is "won" or "claimed" or "failed","ManualReview");
                state="void";
                break;
            default:throw new Refusal("Denied");
        }
        Sql("UPDATE mkt02_reward SET state=@p0 WHERE id=@p1",state,c.Id);
        if(state!="failed") Sql("UPDATE mkt02_release SET held=held-@p0,spent=spent+@p1 WHERE campaign=@p2",
            reward.Cents,state=="void"?0:reward.Cents,reward.Campaign);
        return new(state,c.Id,reward.Rev);
    }
}
