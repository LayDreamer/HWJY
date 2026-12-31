using HWJY.Marketing.Engagement;
using Xunit;

public class PlatformTests
{
    private static readonly OrderTerms Terms = new("uuid",77,"99","dealer","shop","area",
        "item","batch","map","pack","unit","id","binding");
    private static readonly Actor Member = new("person",101,"member",77,"99");

    [Theory]
    [InlineData("member","mine",true)]
    [InlineData("member","bind",true)]
    [InlineData("member","unbind",true)]
    [InlineData("member","redeem",false)]
    [InlineData("dealer","mine",true)]
    [InlineData("dealer","desk",false)]
    [InlineData("editor","approve",false)]
    [InlineData("reviewer","publish",true)]
    [InlineData("reviewer","reject",true)]
    [InlineData("store","redeem",true)]
    [InlineData("manager","settle",false)]
    [InlineData("other","mine",false)]
    public void ScopedIdentity(string role,string action,bool allowed)
    {
        var actor = Member with { Role=role };
        var proof = new OrderEvidence(Terms,actor,null,null);
        Assert.Equal(allowed,proof.Allows(actor,action));
        Assert.False(proof.Allows(actor with { User=202 },action));
        Assert.False(proof.Allows(actor with { Subject="100" },action));
        Assert.False(proof.Allows(actor with { Org=78 },action));
    }

    [Fact]
    public void BindingIsAlwaysTheAuthenticatedPlatformIdentity()
    {
        var proof = new OrderEvidence(Terms,Member,null,null);
        Assert.Equal(new BindingProof("platform","person","person"),proof.Verify(Member,""));
        Assert.Null(proof.Verify(Member,"other"));
        Assert.Null(proof.Verify(Member with { Person="other" },""));
    }
}
