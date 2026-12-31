using HWJY.Marketing.Engagement;
using Xunit;

public class EngagementTests
{
    [Theory]
    [InlineData("member","claim",true)]
    [InlineData("member","credit",false)]
    [InlineData("member","publish",false)]
    [InlineData("editor","approve",false)]
    [InlineData("reviewer","approve",true)]
    [InlineData("manager","claim",false)]
    [InlineData("dealer","redeem",false)]
    [InlineData("store","redeem",true)]
    [InlineData("anonymous","desk",false)]
    public void BusinessIdentity(string role,string command,bool allowed)
    {
        var actor=new Actor("p",1,role,602,"0");
        Assert.Equal(allowed,Access.Can(actor,command));
        Assert.False(Access.Can(actor with {Org=603},command));
        Assert.False(Access.Can(actor with {Subject="1"},command));
    }
}
