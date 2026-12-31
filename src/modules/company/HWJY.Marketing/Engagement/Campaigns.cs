using System.Text.Json;
using System.Security.Cryptography;
using HWJY.Marketing.CampaignDesign;
using HWJY.Marketing.CampaignDesign.Rules;
using HWJY.Marketing.Contracts;

namespace HWJY.Marketing.Engagement;

internal sealed partial class Session
{
    DesignConfig Configuration(Command c)
    {
        Require(c.Value is "coupon" or "cash" or "bottle" or "physical" or "points" && c.Level is "base" or "silver" or "gold"
            && c.Units is >=1 and <=10000 && c.Miss is >=0 and <=10000 && c.Rate is >0 and <=1500000,"UnsupportedRule");
        Require(c.Value!="points" || c.Bonus is >0 and <=10000,"InvalidPoints");
        // A06 tracks the voucher liability in cents. Redemption terms are separately versioned.
        var kind=c.Value is "physical" or "points"?"coupon":c.Value;
        Require(c.Budget is 1500000 or 1600000,"BudgetApprovalRequired");
        var example=DesignRules.Sample(kind);
        if(terms!=null)
        {
            Require(c.Value=="coupon" && c.Store==terms.Shop,"TestCouponOnly");
            example=example with { Groups=[example.Groups[0] with { Product=terms.Product,Batch=terms.Batch,
                Region=terms.AreaKey,Roster=terms.Binding }] };
        }
        return example with {
            RequestedCents=c.Budget,AvailableCents=c.Budget,Authorization=c.Budget==1500000?"TEST-15000":"TEST-16000",
            Start=c.Start,End=c.End,ClaimStart=c.Start,RedeemStart=c.Start,RedeemStore=c.Store,
            ParticipationLimit=c.Limit,ClaimLimit=c.Limit,WinLimit=c.Limit,Period=c.Period,
            ChannelCents=0,FeeBps=0,TargetCount=c.Units+c.Miss,
            Pools=[new("main","weight",1,c.Units+c.Miss,c.Miss,c.Miss,0,false,[new(kind,c.Units,c.Rate,c.Units)])]
        };
    }
    internal Reply Design(Guid key,Command c)
    {
        var store=new DesignStore(tx,actor.User,actor.Org,terms);
        var org=actor.Org.ToString();
        DesignConfig? config=c.Op is "create" or "save" or "trial"?Configuration(c):null;
        if(c.Op=="trial")
        {
            var trial=DesignRules.Evaluate(config,terms:terms);
            return new(trial.Valid?"Valid":"Invalid",Detail:trial.Valid?$"上限 {trial.Budget.TotalCents} 分 · 可用 {trial.Budget.RemainingCents} 分":trial.Issues.First().Reason);
        }
        var receipt=c.Op is "approve" or "reject" ? store.Review(key,new(org,c.Op,c.Id,c.Version)) :
            store.Edit(key,new(org,c.Op,c.Op=="create"?null:c.Id,c.Op=="create"?null:c.Version,
                c.Op=="copy"?(c.Value=="template"?"template":"campaign"):"template",c.Name,config));
        var level=config!=null?c.Level:c.Op=="copy"?"base":Scalar("SELECT grade FROM mkt02_terms WHERE campaign=@p0 AND revision=@p1",c.Id,c.Version);
        Require(level!="","MissingTerms");
        if(config!=null)
            Sql("INSERT INTO mkt02_terms VALUES(@p0,@p1,@p2,@p3,@p4)",receipt.Id,receipt.Revision,level,c.Value,c.Value=="points"?c.Bonus:0);
        else Require(Sql("""
            INSERT INTO mkt02_terms SELECT @p0,@p1,@p2,prize,bonus FROM mkt02_terms WHERE campaign=@p3 AND revision=@p4
            """,receipt.Id,receipt.Revision,level,c.Id,c.Version)==1,"MissingTerms");
        return new(c.Op,receipt.Id,receipt.Revision,level);
    }
    static DateTimeOffset Time(string value)=>DesignRules.Beijing(value,out var time)?time:throw new Refusal("TimeInvalid");
    internal Reply Publish(Command c,bool ready)
    {
        var old=Rows("SELECT phase,revision FROM mkt02_release WHERE campaign=@p0 FOR UPDATE",
            r=>new {State=r.GetString(0),Rev=r.GetInt32(1)},c.Id).SingleOrDefault();
        if(c.Op!="publish")
        {
            Require(old?.Rev==c.Version && ((old.State,c.Op) is ("live","pause") or ("paused","resume")
                or ("live" or "paused","end")),"Stale");
            if(c.Op=="resume") Require(ready,"Unavailable");
            Sql("UPDATE mkt02_release SET phase=@p0 WHERE campaign=@p1",c.Op switch {"pause"=>"paused","resume"=>"live",_=>"ended"},c.Id);
            return new(c.Op,c.Id,c.Version);
        }
        Require(ready && (old==null || old.State=="paused" && old.Rev<c.Version),"NotReady");
        var design=new DesignStore(tx,actor.User,actor.Org,terms).Detail(new(actor.Org.ToString(),c.Id));
        var config=design.Config;
        Require(design is {Kind:"campaign",Status:"approved",Enabled:true} && design.Revision==c.Version &&
            design.BasisRevision==c.Version && config.Pools.Length==1 && config.Pools[0].Prizes.Length==1 &&
            config.Groups.Length==1 && (terms?.Matches(config.Groups[0]) ?? config.Groups[0] is {Product:"P17",Batch:"OLD-01",Region:"A"}) &&
            config.Pools[0] is {Mode:"weight",Rounds:1} && DesignRules.Evaluate(config,terms:terms).Valid &&
            Time(config.End)>Now && Scalar("""
            SELECT 1 FROM mkt_cd_head h JOIN mkt_cd_revision v ON v.DesignId=h.Id AND v.Revision=h.Revision
            WHERE h.Id=@p0 AND h.OrgId=@p1 AND v.Enabled=1 AND h.Kind='template' FOR SHARE
            """,design.TemplateId,actor.Org)=="1","CheckDesign");
        var grade=Scalar("SELECT grade FROM mkt02_terms WHERE campaign=@p0 AND revision=@p1",c.Id,c.Version);
        Require(grade=="base" || Scalar("SELECT 1 FROM mkt02_policy WHERE kind='level' AND code=@p0 AND effective<=UTC_TIMESTAMP() LIMIT 1",grade)=="1","MissingLevel");
        var prize=config.Pools[0].Prizes[0];
        if(old==null) Sql("INSERT INTO mkt02_release(campaign,revision,phase,budget,quota) VALUES(@p0,@p1,'live',@p2,@p3)",
            c.Id,c.Version,config.RequestedCents,prize.Count);
        else
        {
            var prev=Version(c.Id,old.Rev);
            Require(prev.Period==config.Period,"PeriodConflict");
            Require(Sql("""
                UPDATE mkt02_release SET revision=@p0,phase='live',budget=@p1,quota=@p2
                WHERE campaign=@p3 AND issued<=@p2 AND held+spent+(@p2-issued)*@p4<=@p1
                """,c.Version,config.RequestedCents,prize.Count,c.Id,prize.PriceCents)==1,"LiabilityConflict");
        }
        return new(Time(config.Start)>Now?"Scheduled":"Published",c.Id,c.Version);
    }
    DesignConfig Version(string id,int version)=>JsonSerializer.Deserialize<DesignConfig>(
        Scalar("SELECT Config FROM mkt_cd_revision WHERE DesignId=@p0 AND Revision=@p1",id,version))!;

    internal Reply Scan(Command c,ScanFact? fact,string request)
    {
        var member=Self();
        Require(member!="" && Scalar("SELECT 1 FROM mkt02_binding WHERE member=@p0 AND active=1 LIMIT 1 FOR SHARE",member)=="1","IdentityRequired");
        if(fact==null) throw new Refusal("Unavailable");
        Require(fact.Owner==actor.Person,"IdentityMismatch");
        Require(fact.Status=="verified",fact.Status=="conflict"?"CodeConflict":"EvidencePending");
        var release=Rows("SELECT revision,phase,issued,quota,budget-held-spent FROM mkt02_release WHERE campaign=@p0 FOR UPDATE",
            r=>new {Rev=r.GetInt32(0),State=r.GetString(1),Issued=r.GetInt32(2),Quota=r.GetInt32(3),Left=r.GetInt32(4)},c.Id)
            .SingleOrDefault()??throw new Refusal("NotPublished");
        var existing=Rows("SELECT id,member,revision,outcome FROM mkt02_entry WHERE campaign=@p0 AND physical=@p1",
            r=>new {Id=r.GetString(0),Member=r.GetString(1),Rev=r.GetInt32(2),Outcome=r.GetString(3)},c.Id,fact.Node.PhysicalItemId).SingleOrDefault();
        if(existing!=null) return existing.Member==member?new(existing.Outcome,existing.Id,existing.Rev,"Replay"):new("Used");
        Require(release.State=="live" && release.Rev==c.Version,"StoppedOrChanged");
        var config=Version(c.Id,c.Version);
        var now=Now;
        Require(now>=Time(config.Start) && now<Time(config.End),"OutsideWindow");
        var group=config.Groups.Single();
        Require(fact.Product==group.Product && fact.Batch==group.Batch && fact.Channel==config.Channel &&
            fact.Region==group.Region && fact.Pack=="bottle" && fact.Order!="" && fact.Evidence!="" && fact.Node.PhysicalItemId!="","Ineligible");
        var grade=Scalar("SELECT grade FROM mkt02_member WHERE id=@p0",member);
        var minimum=Scalar("SELECT grade FROM mkt02_terms WHERE campaign=@p0 AND revision=@p1",c.Id,c.Version);
        Require(minimum=="base" || grade==minimum,"GradeMismatch");
        var day=now.Date;
        var used=Scalar("""
            SELECT COUNT(*) FROM mkt02_entry WHERE campaign=@p0 AND member=@p1 AND (@p2='campaign' OR business_day=@p3)
            """,c.Id,member,config.Period,day);
        Require(int.Parse(used)<config.ParticipationLimit,"Limit");
        var pool=config.Pools.Single();
        var prize=pool.Prizes.Single();
        var missed=int.Parse(Scalar("SELECT COUNT(*) FROM mkt02_entry WHERE campaign=@p0 AND outcome='Miss'",c.Id));
        var remaining=release.Quota-release.Issued;
        var slots=remaining+Math.Max(0,pool.MissCount-missed);
        Require(slots>0,"Exhausted");
        var draw=RandomNumberGenerator.GetInt32(slots);
        var won=draw<remaining;
        var outcome=won?"Won":"Miss";
        Sql("""
            INSERT INTO mkt02_entry VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10)
            """,request,c.Id,c.Version,member,fact.Node.PhysicalItemId,fact.Order,fact.Evidence,grade,day,outcome,draw);
        if(won)
        {
            Require(release.Left>=prize.PriceCents,"InsufficientBudget");
            Sql("UPDATE mkt02_release SET issued=issued+1,held=held+@p0 WHERE campaign=@p1",prize.PriceCents,c.Id);
            Sql("INSERT INTO mkt02_reward(id,kind,cents,state) VALUES(@p0,@p1,@p2,'won')",request,Scalar("SELECT prize FROM mkt02_terms WHERE campaign=@p0 AND revision=@p1",c.Id,c.Version),prize.PriceCents);
        }
        return new(outcome,request,c.Version);
    }
}
