using HWJY.Marketing.Contracts;
using HWJY.Marketing.Engagement;
using HWJY.Marketing.Stocktake;
using HWJY.Data.Contracts;
using System.Text.Json;
using Xunit;

namespace HWJY.Marketing.Tests;

public sealed class Mkt04Tests
{
    static readonly string[] Ids=Enumerable.Range(1,24).Select(i=>Store.Hash(i.ToString())).ToArray();
    static OrderLine Sale=>new("10","20","D","S","R","P","B","M","U1","PK","17",4,
        "sale","S1","R1",Ids,"owner","proof","P1","瓶");
    static OrderLine Back=>Sale with { Kind="return",Original="S1",Doc="B1",Physical=Ids[..12] };

    [Theory]
    [InlineData("U2",18)]
    [InlineData("U1",18)]
    [InlineData("U2",12)]
    [InlineData("",12)]
    public void Original24Returned12RejectNewConversion(string version,int n)
    {
        Assert.Throws<StockFault>(()=>ChannelStore.CheckRemaining(Sale,24,[(12,Back)],Ids[^n..],new(version,"P1",n)));
    }
    [Fact]
    public void MixedPackagingAfterNormalizationAndExhaustion()
    {
        ChannelStore.CheckRemaining(Sale,24,[(12,Back)],Ids[12..],new("U1","P1",12));
        Assert.Throws<StockFault>(()=>ChannelStore.CheckRemaining(Sale,24,[(12,Back)],Ids[12..],new("U1","P1",18)));
        Assert.Throws<StockFault>(()=>ChannelStore.CheckRemaining(Sale,24,[(12,Back)],Ids[..1],null));
        Assert.Throws<StockFault>(()=>ChannelStore.CheckRemaining(Sale,24,[(12,Back)],Ids[12..14],new("U1","P2",2)));
    }
    [Fact]
    public void OpenedOrUnprovedCannotBeRefunded()
    {
        Assert.Throws<StockFault>(()=>ChannelStore.CheckRemaining(Sale,24,[(12,Back with {Kind="open"})],Ids[..1],null));
        Assert.Throws<StockFault>(()=>ChannelStore.CheckRemaining(Sale,23,[],Ids[..1],null));
        Assert.Throws<StockFault>(()=>ChannelStore.CheckRemaining(Sale,24,[(12,Back with {Subject="21"})],Ids[12..],null));
        Assert.Throws<StockFault>(()=>ChannelStore.CheckRemaining(Sale with {UnitRule=""},24,[],Ids[..1],null));
    }
    [Theory]
    [InlineData("",null)]
    [InlineData("order",1)]
    [InlineData("line",3)]
    [InlineData("bottle",17)]
    public void OnlyExplicitTrialCanEstimate(string mode,int? expected)
    {
        var r=ChannelStore.Estimate([5,0,8,4],mode);
        Assert.Equal(expected,r.Estimate);
        Assert.Equal("PendingReview",r.Status);
        Assert.Equal(0,ChannelStore.Estimate([], "order").Estimate);
    }
    [Theory]
    [InlineData("unknown","QueryOriginal")]
    [InlineData("claimed","ClaimedReview")]
    [InlineData("redeemed","RedeemedReview")]
    [InlineData("won","FrozenReview")]
    [InlineData("confirmed","ReceivedReview")]
    [InlineData("void","Voided")]
    [InlineData("none","QualificationLost")]
    public void ReturnedRightsNeverDebit(string state,string reason)
    {
        Assert.Equal(reason,Mkt04Rights.Reason(state,true,false));
        Assert.Equal("OpenedReview",Mkt04Rights.Reason("won",false,true));
    }
    [Fact]
    public void SplitRefundsAndCompletedReplayKeepFrozenTerms()
    {
        var terms=new OrderTerms("local",10,"20","D","S","R","P","B","M","PK","U1","P1","scope");
        var second=Back with {Doc="B2",Physical=Ids[12..]};
        var order=new VerifiedOrder(Sale,new DateTime(2026,12,30,15,59,59,DateTimeKind.Utc),"R1",[Back,second,second],[]);
        var trial=ReturnReview.Calculate(terms,order,31,131,25,"V1");
        Assert.Equal(24,trial.Returned);
        Assert.Equal("BalanceReview",trial.State);
        Assert.Equal(131,trial.RebateNumerator/trial.Denominator);
        Assert.Equal(0,ReturnReview.Eligibility(order,false));
        Assert.Throws<Refusal>(()=>ReturnReview.Calculate(terms,order with {Returns=[Back,second with {UnitRule="V2"}]},31,131,25,"V1"));
    }

    [Fact]
    public void StockProjectionRequiresTheOriginalPartitionPartyAndQuantity()
    {
        var fact=new StockFact("10","20","30","D","SHOP",2,0,-2,0,DateTime.UtcNow);
        bool Valid(StockFact f)=>StockProjection.Matches(f,10,20,30,"D","SHOP","return",2);
        Assert.True(Valid(fact));
        Assert.False(Valid(fact with {SubjectId="21"}));
        Assert.False(Valid(fact with {OrgId="11"}));
        Assert.False(Valid(fact with {TaskId="31"}));
        Assert.False(Valid(fact with {StockDelta=3}));
        Assert.False(Valid(fact with {Party="OTHER"}));
    }

    [Fact]
    public void ProofPinsRevisionDigestPageAndOriginal()
    {
        var v=new FeedVersion(new("Nanda","I",11,"9","Marketing",true),"1","A",1);
        int after=0;
        FeedLine[] items=[new(1,"Product","Ready",new("T","O","I","11","17","k","1","9","1","G1-9",
            "P","P1","M","U","瓶",24,null,"A"))];
        var hash=Store.Hash(JsonSerializer.Serialize(new {v,after,items},JsonSerializerOptions.Web));
        var page=new FeedPage(v,0,1,items,hash);
        CollectPages.VerifyProof(page);
        foreach(var tampered in new[]{page with {After=1},page with {Next=0},page with {Proof="forged"},
            page with {Version=v with {Revision="2"}},page with {Version=v with {Digest="B"}},
            page with {Items=[items[0] with {Fact=items[0].Fact with {Quantity=18}}]}})
            Assert.Throws<Refusal>(()=>CollectPages.VerifyProof(tampered));
    }
}
