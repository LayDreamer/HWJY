using System;
using System.Collections.Generic;
using HWJY.Collector.Core;
using HWJY.Collector.Local;
using HWJY.Data;
using Xunit;

namespace ZhonTai.Admin.Tests.G1;

[Trait("P0Gate", "Required"), Trait("G1", "Unit")]
public sealed class CoreRulesTests
{
    [Fact]
    public void Synthetic04CAndChainGaps()
    {
        var rows=System.Linq.Enumerable.Range(0,249);
        var outcomes=new List<string>();
        foreach(int i in rows)
            outcomes.Add(SandboxProjection.Compare(1,i<3?2:1,4,i<243?0:i==243?3:4,null,null));
        Assert.Equal(3,outcomes.FindAll(x=>x=="商品不一致").Count);
        Assert.Equal(240,outcomes.FindAll(x=>x=="数量缺失或非正").Count);
        Assert.Single(outcomes.FindAll(x=>x=="数量不匹配"));
        Assert.Equal(5,outcomes.FindAll(x=>x=="数量相同但单位不可比").Count);
        Assert.DoesNotContain("严格匹配",outcomes);
        PublishedReader.CheckChain([(10,0,1),(11,10,2)],10,11);
        Assert.Throws<System.IO.InvalidDataException>(()=>PublishedReader.CheckChain([(10,0,1),(13,12,3)],10,13));
        Assert.Throws<System.IO.InvalidDataException>(()=>PublishedReader.CheckChain([(11,10,2)],10,11));
    }

    [Fact]
    public void T17_T18_DigestRetainsTypeOrderAndText()
    {
        string[] values = ["null", "\"\"", "1", "\"1\"", "\"01\"", "\"1.\"", "\"1 \"", "\"KeY\"", "\"key\""];
        var hashes = new HashSet<string>();
        foreach (string value in values) Assert.True(hashes.Add(new Batch([value]).Digest));
        Assert.Equal(new Batch(values).Digest, new Batch([.. values]).Digest);
        Assert.NotEqual(new Batch(["null", "1"]).Digest, new Batch(["1", "null"]).Digest);
    }

    [Fact]
    public void T20_UnknownCategoryIsNotAConfirmedMatch()
    {
        HashSet<(string Company, string Id)> catalog = [("first", "100"), ("other", "101")];
        Assert.Equal("无有效分类", Quality.Category(null, "first", catalog));
        Assert.Equal("无有效分类", Quality.Category("0", "first", catalog));
        Assert.Equal("分类待核", Quality.Category("100", "first", null));
        Assert.Equal("分类匹配", Quality.Category("100", "first", catalog));
        Assert.Equal("分类失配", Quality.Category("101", "first", catalog));
        Assert.Equal("分类失配", Quality.Category("199", "first", catalog));
    }

    [Fact]
    public void T43_T44_IntervalsAreHalfOpen()
    {
        var start = DateTime.UnixEpoch;
        var until = start.AddSeconds(5);
        Assert.True(MappingService.Overlaps(start, null, until, null));
        Assert.False(MappingService.Overlaps(start, until, until, null));
        Assert.False(MappingService.Overlaps(until, null, start, until));
        Assert.True(MappingService.Overlaps(start, until.AddTicks(1), until, null));
    }

    [Theory]
    [InlineData(null, "Development", "Development")]
    [InlineData("", "Development", "Development")]
    [InlineData("unknown", "Development", "Development")]
    [InlineData("lab", "Production", "Development")]
    [InlineData("demo", "Development", "Production")]
    [InlineData("demo", "Staging", "Staging")]
    public void T58_T59_NoImplicitOrNonDevelopmentAccess(string stack, string web, string dotnet)
    {
        Assert.Equal("G1.Disabled", Assert.Throws<InvalidOperationException>(() => new LocalTarget(stack, "invalid", web, dotnet)).Message);
    }

    [Fact]
    public void T59_WrongTargetFailsBeforeReadingOrConnecting()
    {
        Assert.Equal("G1.Target", Assert.Throws<InvalidOperationException>(() =>
            new LocalTarget("demo", "outside-project", "Development", "Development")).Message);
    }
}
