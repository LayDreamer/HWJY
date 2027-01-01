using HWJY.Marketing.CampaignDesign.Rules;
using HWJY.Marketing.Contracts;
using Xunit;

public class Campaign210Tests
{
    static CampaignPlan Plan()=>new("组合","combo","开瓶","负责","2027-01-01 00:00:00","2027-02-01 00:00:00",
        "区域",1,4,2,new("1","商品","500ml","瓶","2",1,"A",4),"会员","普通","经销商","门店",3,2,1,"每日",true,
        "拒绝重复","待核阻断","拒绝",[new("coupon",1,100,1),new("cash",2,200,1)],1,200,500,
        new("券","条件","活动门店",1,"同款"),new(1,2,3,true,4,"门店","有效开瓶","本域","本部",40,"1"),
        new("标题","说明","规则","按钮","奖励","poster",["首页","中","未中","奖尽","暂停"]));

    [Theory]
    [InlineData(false,20)]
    [InlineData(true,40)]
    public void AllocationRespectsLegacyAndRejectsAbnormalProofs(bool legacy,int expected)
    {
        var proofs=Enumerable.Range(1,40).Select(i=>(Status:"正常",Origin:i%2==0?"接管旧码":"汉武新码"))
            .Concat(new[]{"已退货","已撤核","历史权益待核","历史参与","无效码"}.Select(status=>(Status:status,Origin:"汉武新码")));
        var available=proofs.Count(x=>CampaignPolicy.Eligible(x.Status,x.Origin,legacy));
        Assert.Equal(expected,available);
        Assert.False(CampaignPolicy.Eligible("正常","未知",legacy));
        var p=Plan() with{Legacy=legacy,Item=Plan().Item! with{Quantity=expected}};
        Assert.Empty(CampaignPolicy.Evaluate(p,available).Issues);
        Assert.Contains(CampaignPolicy.Evaluate(p with{Item=p.Item! with{Quantity=expected+1}},available).Issues,x=>x.Field=="3");
        Assert.Contains(CampaignPolicy.Evaluate(p with{Item=p.Item! with{Unit="个"}},available).Issues,x=>x.Field=="3");
    }

    [Fact] public void HardCaps()
    {
        var p=Plan();
        var c=CampaignPolicy.Evaluate(p,4);
        Assert.Empty(c.Issues);
        Assert.Equal((4,3,200,500,0,40,16),(c.Slots,c.Awards,c.Unit,c.Maximum,c.Balance,c.Channel,c.Reverse));
        Assert.Equal(1,CampaignPolicy.Evaluate(p with{Budget=499},4).Gap);
        Assert.Contains(CampaignPolicy.Evaluate(p,null).Issues,i=>i.Field=="3");
        Assert.Contains(CampaignPolicy.Evaluate(p with{Channel=p.Channel with{Budget=39}},4).Issues,i=>i.Field=="6");
    }
    [Fact] public void PreventTemplateStockAndUnknownComponents()
    {
        var p=Plan();
        Assert.Contains(CampaignPolicy.Evaluate(p,null,true).Issues,i=>i.Field=="3");
        Assert.Contains(CampaignPolicy.Evaluate(p with{Page=p.Page with{Component="unknown"}},4).Issues,i=>i.Field=="7");
        Assert.Contains(CampaignPolicy.Evaluate(p with{End=p.Start},4).Issues,i=>i.Field=="2");
    }
    [Theory]
    [InlineData("超领取上限")]
    [InlineData("超参与上限")]
    [InlineData("超中奖上限")]
    [InlineData("活动未开始")]
    [InlineData("活动已结束")]
    [InlineData("历史权益待核")]
    [InlineData("已退货")]
    [InlineData("已撤核")]
    [InlineData("跨区域")]
    [InlineData("无权限门店")]
    [InlineData("会员等级不符")]
    [InlineData("奖池耗尽")]
    [InlineData("预算不足")]
    public void Negative(string reason)=>Assert.Equal(reason,CampaignPolicy.Simulate(Plan(),reason));
}
