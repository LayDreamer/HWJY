using HWJY.Marketing.Stocktake;
using Xunit;

namespace HWJY.Marketing.Tests;

public sealed class ChannelTests
{
    [Fact]
    public void ShipmentReceiptSaleReturnAndOpeningConserveBottles()
    {
        int stock=0,transit=0,net=0,opened=0;
        foreach(var (kind,n) in new[]{("opening",100),("ship",40),("receive",35),("sale",10),("return",2),("open",6)})
        {
            var change=ChannelStore.Deltas(kind,new string[n]);
            stock+=change.Stock;
            transit+=change.Transit;
            net+=change.Sale;
            opened+=change.Open;
            Assert.Equal(100,stock+transit+net);
        }
        Assert.Equal((87,5,8,6),(stock,transit,net,opened));
        Assert.Throws<StockFault>(()=>ChannelStore.Deltas("scan",["x"]));
    }

    [Theory]
    [InlineData("reject")]
    [InlineData("reverse")]
    public void OnlyInTransitIsReversed(string kind)
    {
        var change=ChannelStore.Deltas(kind,["a","b"]);
        Assert.Equal((2,-2,0,0),(change.Stock,change.Transit,change.Sale,change.Open));
    }

    [Theory]
    [InlineData("bot-01")]
    [InlineData("BOT-01 ")]
    [InlineData("BOT-０１")]
    [InlineData("BOT-1")]
    [InlineData("CONFLICT-01")]
    public void DoesNotCoerceCodes(string alias)
    {
        var plan=new Plan("first","channel1","2026-09","V1","W01","B01","00018","OLD-01","2026-09-30T16:00:00+08:00","TEST-REF-01");
        var snapshot=StockRules.Freeze(plan,"51001","850802000000000001");
        Assert.Throws<StockFault>(()=>SampleCatalog.Recognize(plan,snapshot,new("code",1,"瓶",alias),1,"code").ToArray());
    }
}
