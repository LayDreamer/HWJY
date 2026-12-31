using HWJY.Marketing.Contracts;
using HWJY.Marketing.Engagement;
using Xunit;

public class LinkTests
{
    static readonly OrderTerms Terms=new("test",701,"9001","DIST7","SHOP7","X","SKU7","L77","M7","PACK7","U7","ID7","R7");
    static readonly string[] Bottles=Enumerable.Range(1,10).Select(x=>x.ToString("D64")).ToArray();
    static readonly OrderLine Sale=new("701","9001","DIST7","SHOP7","X","SKU7","L77","M7","U7","PACK7",
        "77",3,"sale","S7","R7",Bottles,"person","proof","ID7","瓶");
    static OrderLine Back(string doc,int start,int quantity)=>Sale with {
        Doc=doc,Kind="return",Original=Sale.Doc,Physical=Bottles.Skip(start).Take(quantity).ToArray()};
    static VerifiedOrder Order(params OrderLine[] rows)=>new(Sale,DateTime.UtcNow,"R7",rows,[]);
    static TrialBalance Calc(params OrderLine[] rows)=>ReturnReview.Calculate(Terms,Order(rows),33,101,0,"V01");

    [Fact]
    public void ReplayOutOfOrderAndCap()
    {
        var first=Back("A",0,2);
        var next=Back("B",2,3);
        var last=Back("C",5,5);
        Assert.Equal(8,Calc(first).Remaining);
        Assert.Equal(Calc(first),Calc(first,first));
        Assert.Equal(Calc(first,next),Calc(next,first));
        Assert.Equal(5,Calc(next,first).Remaining);
        Assert.Throws<Refusal>(()=>Calc(first,next,Back("D",4,6)));
        var result=Calc(next,last,first);
        Assert.Equal((0,330L,1010L,10,"V01"),(result.Remaining,result.PointsNumerator,result.RebateNumerator,result.Denominator,result.Rule));
        Assert.Equal("BalanceReview",ReturnReview.Calculate(Terms,Order(first),33,101,30,"V01").State);
        Assert.Equal("V02",ReturnReview.Calculate(Terms,Order(first),30,90,0,"V02").Rule);
        Assert.Throws<Refusal>(()=>Calc(first,Back("A",2,2)));
    }
    [Fact]
    public void AlternativeCountingDoesNotChangeEligibilityKeys()
    {
        var order=Order(Back("A",0,2)) with {Opened=Bottles.Skip(2).Take(6).ToArray()};
        Assert.Equal(1,ReturnReview.Eligibility(order,true));
        Assert.Equal(2,ReturnReview.Eligibility(order,false));
        Assert.Throws<Refusal>(()=>ReturnReview.Calculate(Terms,order with {Returns=[Back("A",1,2)]},30,0,0,"V01"));
    }
    [Fact]
    public void SameCodeCannotCrossScopes()
    {
        var other=Terms with {Org=702,Subject="9002",Shop="SHOP8",Product="SKU8",Batch="L88"};
        foreach(var line in new[]{Sale with {Org="702"},Sale with {Subject="9002"},Sale with {Mapping=""},
            Sale with {Store="SHOP8"},Sale with {Batch="L88"},Sale with {Packaging=""},Sale with {StandardId="bad"}})
            Assert.False(Terms.Accepts(line));
        Assert.False(other.Accepts(Sale));
        Assert.Throws<Refusal>(()=>Calc(Back("A",0,2) with {Original="S9"}));
        var actor=new Actor("person",17,"member",701,"9001");
        var proof=new OrderEvidence(Terms,actor,Order(Back("A",0,2)),Bottles[2]);
        Assert.NotNull(proof.Resolve(actor,"S7"));
        Assert.Null(proof.Resolve(actor with {User=18},"S7"));
        Assert.Null(proof.Resolve(actor with {Role="channel"},"S7"));
        Assert.Null(new OrderEvidence(Terms,actor,Order(Back("A",0,2)),Bottles[1]).Resolve(actor,"S7"));
        Assert.Null(new OrderEvidence(Terms,actor,null,null).Resolve(actor,"S7"));
    }
}
