using HWJY.Marketing.Contracts;
using ZhonTai.Admin.Core.Dto;

namespace HWJY.Marketing.CampaignDesign.Rules;

internal static class CampaignPolicy
{
    internal static readonly TrialMember[] Members = [new("M01","普通"),new("M02","银卡"),new("M03","金卡"),new("M04","金卡")];
    internal static readonly string[] Scenarios = ["有效码","无效码","重复码","跨区域","无权限门店","商品不匹配","会员等级不符",
        "超参与上限","超中奖上限","超领取上限","活动未开始","活动已暂停","活动已结束","奖池耗尽","预算不足","历史权益待核","已撤核","已退货","历史参与"];
    internal static void Require(bool ok,string reason)
    {
        if (!ok) throw ResultOutput.Exception(reason,"Mkt05.Rule");
    }
    internal static DateTimeOffset Time(string value) =>
        DesignRules.Beijing(value,out var date) ? date : throw ResultOutput.Exception("时间无效","Mkt05.Time");

    internal static bool Eligible(string verdict,string origin,bool legacy) =>
        verdict=="正常" && (origin=="汉武新码" || legacy && origin=="接管旧码");

    internal static Projection Evaluate(CampaignPlan p,int? available,bool template=false)
    {
        var issues=new List<DesignIssue>();
        void Check(bool ok,int step,string why)
        {
            if(!ok) issues.Add(new(step.ToString(),"Mkt05.Step"+step,why));
        }
        bool Text(params string[] fields)=>fields.All(x=>!string.IsNullOrWhiteSpace(x) && x.Length<=500);
        var a=p.Prizes;
        var ch=p.Channel;
        var page=p.Page;
        Require(a is {Length: >0 and <=5} && a.All(x=>x!=null) && ch!=null && page!=null && p.Offer!=null,"请补全活动结构");
        Require(p.Prizes!.All(x=>x.Kind!=null) && p.Start!=null && p.End!=null && page!.Tips is {Length:5} &&
            page.Tips.All(x=>x!=null),"页面或奖项结构不完整");
        var types=a!.Select(x=>x.Kind).ToHashSet();
        Check(p.Play switch
        {
            "cash" or "coupon" or "bottle"=>types.Contains(p.Play) && types.All(k=>k==p.Play || k is "physical" or "points"),
            "combo"=>types.Contains("cash") && types.Contains("coupon"), _=>false
        },1,"玩法与主奖项不一致");
        Check(Text(p.Name,p.Intro,p.Region) && p.Name.Length<=80,2,"填写名称、说明和区域");
        if(!template)
        {
            Check(Text(p.Owner) && DesignRules.Beijing(p.Start!,out var start) && DesignRules.Beijing(p.End!,out var end) && end>start,2,"核对责任人及活动起止时间");
            Check(p.Shops>0 && p.Target>0 && p.Wins>0 && p.Wins<=p.Target,2,"核对覆盖、参与和中奖目标");
            Check(p.Item is {Quantity:>0,Revision:>0} item && Text(item.Product,item.Spec,item.Name,item.UnitId,item.Batch) && item.Unit=="瓶",3,"缺少已核准的瓶装单位或包装换算、批次及数量，仅可保存待核草稿");
            Check(available.HasValue && available>=p.Item?.Quantity,3,available==null?"无可核实投放凭据":"可投放瓶数不足");
        }
        else Check(p.Item==null,3,"模板不能绑定投放库存");
        Check(p.Grade is "普通" or "银卡" or "金卡" && p.Participant=="会员" && Text(p.Dealer,p.Shop)
            && p.Period is "活动期" or "每日" && p.ParticipationLimit>0 && p.WinLimit>0 && p.ClaimLimit>0
            && p.History=="拒绝重复" && p.Pending=="待核阻断" && p.Abnormal=="拒绝",4,"核对会员、渠道、三个独立上限和历史异常处理");
        Require(a.All(x=>x.Count is >0 and <=100000 && x.PriceCents is >=0 and <=10000000 && x.Value is >0 and <=100000)
            && p.Miss is >=0 and <=100000 && new[]{ch!.Dealer,ch.Shop,ch.Extra,ch.Amount}.All(x=>x is >=0 and <=1000000),"份数、分值或数量超出隔离试算范围");
        Check(types.Count==a.Length && a.All(x=>(x.Kind is "cash" or "coupon" or "bottle" or "physical" or "points")
            && x.PriceCents>0 && (x.Kind is "physical" or "points" || x.Value==1)),5,"奖项类型须唯一，单价或估值须为正整数分");
        var offer=p.Offer!;
        Check(Text(offer.Terms,offer.Stores) && offer.Days is >0 and <=3650 && (!types.Contains("coupon") || Text(offer.Type))
            && (!types.Contains("bottle") || offer.Exchange=="同款"),5,"核对券种、同款兑换、门店、有效期及使用条件");
        var awards=a.Sum(x=>x.Count);
        var slots=awards+p.Miss;
        int unit=a.Max(x=>x.PriceCents);
        long maximum=a.Sum(x=>(long)x.Count*x.PriceCents);
        long reverse=ch!.Reverse?(long)slots*ch.Amount:0;
        long channel=(long)slots*(ch.Dealer+ch.Shop+ch.Extra)+reverse;
        Require(maximum<=int.MaxValue && channel<=int.MaxValue && p.Budget>=0 && ch.Budget>=0,"金额超出整数分范围");
        Check(unit<=p.Cap && (template || slots<=p.Item?.Quantity),5,"单瓶上限或投放数量不足");
        Check(maximum<=p.Budget,5,"奖励超预算，需专项复核");
        Check(Text(ch.Payer,ch.Range,ch.Condition) && (!ch.Reverse || ch.Amount>0 && ch.Tier is "门店" or "经销商" &&
            (template || ch.Product==p.Item?.Product)),6,"核对费用归属、反向红包商品、层级及生效条件");
        Check(channel<=ch.Budget,6,"渠道超预算，需专项复核");
        Check(page!.Component=="mobile.210.1" && Text(page.Title,page.Intro,page.Button,page.Rules,page.Reward)
            && page.Material is "poster" or "card" && page.Tips is {Length:5} && Text(page.Tips),7,"补全五种页面文案和素材");
        return new(slots,awards,unit,(int)maximum,p.Budget-(int)maximum,(int)channel,(int)reverse,
            Math.Max(0,(int)maximum-p.Budget),available,issues.ToArray());
    }

    internal record Attempt(string Phase,string Verdict,bool Duplicate,bool Product,bool Region,bool Shop,
        bool Level,int Participated,int Won,int Claimed,int Used,int Spent,bool Winning,int Cost);
    internal static string Decide(CampaignPlan p,Attempt x)
    {
        if(x.Phase!="执行中") return x.Phase switch {"待生效"=>"活动未开始","已暂停"=>"活动已暂停","已结束" or "已终止" or "已结算"=>"活动已结束",_=>"未发布"};
        if(x.Verdict!="正常")return x.Verdict;
        if(x.Duplicate)return "重复码";
        if(!x.Product)return "商品不匹配";
        if(!x.Region)return "跨区域";
        if(!x.Shop)return "无权限门店";
        if(!x.Level)return "会员等级不符";
        if(x.Participated>=p.ParticipationLimit)return "超参与上限";
        if(x.Winning && x.Won>=p.WinLimit)return "超中奖上限";
        if(x.Used>=p.Prizes.Sum(a=>a.Count)+p.Miss)return "奖池耗尽";
        if(x.Cost>p.Budget-x.Spent)return "预算不足";
        return "通过";
    }
    internal static string Claim(CampaignPlan p,int used)=>used>=p.ClaimLimit?"超领取上限":"通过";
    internal static string Simulate(CampaignPlan p,string scenario)
    {
        Require(Scenarios.Contains(scenario),"未识别试扫场景");
        var x=new Attempt("执行中","正常",false,true,true,true,true,0,0,0,0,0,true,p.Prizes[0].PriceCents);
        if(scenario=="超领取上限")return Claim(p,p.ClaimLimit);
        return Decide(p,scenario switch {
            "有效码"=>x, "重复码"=>x with{Duplicate=true},"跨区域"=>x with{Region=false},
            "无权限门店"=>x with{Shop=false},"商品不匹配"=>x with{Product=false},"会员等级不符"=>x with{Level=false},
            "超参与上限"=>x with{Participated=p.ParticipationLimit},"超中奖上限"=>x with{Won=p.WinLimit},
            "活动未开始"=>x with{Phase="待生效"},"活动已暂停"=>x with{Phase="已暂停"},"活动已结束"=>x with{Phase="已结束"},
            "奖池耗尽"=>x with{Used=int.MaxValue},"预算不足"=>x with{Spent=p.Budget},_=>x with{Verdict=scenario}});
    }
}
