using System;
using HWJY.Data.Data01;
using HWJY.Data.Contracts.Data01;
using Xunit;

namespace ZhonTai.Admin.Tests;

[Trait("P0Gate","Required")]
public sealed class Data01Tests
{
    private readonly Rule field=new("Field","Product","amount","2020-01-01T00:00:00Z","2030-01-01T00:00:00Z",
        Source:"Nanda",Instance:"S1",Field:"a",Basis:"EV1",Conversion:"Money");

    [Theory]
    [InlineData("Money","1.234")]
    [InlineData("Integer","1.1")]
    [InlineData("Quantity","0.00001")]
    [InlineData("Date","2026-02-29")]
    [InlineData("Instant","2026-03-04")]
    [InlineData("Text","")]
    [InlineData("Text","1;DROP TABLE")]
    public void ErrorsAreExplicit(string type,string value) =>
        Assert.Throws<Reject>(()=>Governance.ConvertField(field with {Conversion=type},value));

    [Fact]
    public void AbsoluteTimeAndCode()
    {
        Assert.Equal(Governance.Time("2025-12-31T16:00:00Z"),Governance.Time("2026-01-01T00:00:00+08:00"));
        var code=field with {Conversion="Code",Dictionary=new(){{"A","01"}}};
        Assert.Equal("01",Governance.ConvertField(code,"A"));
        Assert.Throws<Reject>(()=>Governance.ConvertField(code,"a"));
    }
    [Fact]
    public void SourceKeyIsNotTheTargetOrDisplayCode()
    {
        var map=field with {Kind="Mapping",Key="source",Code="AX"};
        Assert.Equal(Governance.Identity(map),Governance.Identity(map with {Target="B",Code="Y"}));
        Assert.NotEqual(Governance.Identity(map),Governance.Identity(map with {Instance="S2"}));
        Assert.Throws<Reject>(()=>Governance.Validate(field with {Conversion="SQL"}));
    }
}
