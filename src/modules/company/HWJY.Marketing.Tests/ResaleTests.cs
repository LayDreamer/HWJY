using HWJY.Marketing.Engagement;
using HWJY.Marketing.Contracts;
using HWJY.Marketing.Stocktake;
using Xunit;

public class ResaleTests
{
    private static readonly string Bottle=new('A',64);
    private static readonly OrderTerms Terms=new("u",1,"2","d","s","r","p","b","m","pack","unit","standard","scope");
    private static readonly Actor Member=new("buyer",9,"member",1,"2");
    private static OrderLine Row(string doc,string kind,string parent)=>new("1","2","d","s","r","p","b","m",
        "unit","pack","7",3,kind,doc,parent,[Bottle],"buyer","proof","standard","瓶");

    [Fact]
    public void ReturnBreaksOldProofAndResaleNeedsReview()
    {
        var receipt=Row("R","receive","S");
        var first=Row("A","sale","R");
        var back=Row("B","return","A");
        var second=Row("C","sale","B");
        OrderReader.ValidateParent(first,receipt);
        OrderReader.ValidateParent(back,first);
        OrderReader.ValidateParent(second,back);
        var before=new VerifiedOrder(first,DateTime.UtcNow,"R",[],[]);
        ScanFact? Scan(VerifiedOrder order)=>new OrderEvidence(Terms,Member,order,Bottle).Resolve(Member,order.Sale.Doc);
        Assert.NotNull(Scan(before));
        Assert.Null(Scan(before with {Returns=[back]}));
        Assert.Null(Scan(before with {Opened=[Bottle]}));
        var resale=before with {Sale=second,PriorDocuments=["B","A"]};
        Assert.Null(Scan(resale));
        Assert.Equal(0,ReturnReview.Eligibility(resale,false));
        Assert.Equal("ResaleReview",ReturnReview.Calculate(Terms,resale,10,15,7,"r2").State);
        Assert.Throws<Refusal>(()=>OrderReader.ValidateParent(second,receipt));
        Assert.Throws<Refusal>(()=>OrderReader.ValidateParent(second,back with {Version=4}));
        Assert.Throws<Refusal>(()=>OrderReader.ValidateParent(second,back with {Physical=[new string('B',64)]}));
        Assert.Throws<Refusal>(()=>OrderReader.ValidateParent(second,back with {Task="8"}));
    }
}
