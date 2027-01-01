#nullable enable
using System.IO;
using HWJY.Data.Governance;
using Xunit;

namespace ZhonTai.Admin.Tests.G1;

[Trait("P0Gate","Required"),Trait("NdProduct","Unit")]
public class NdProductTests
{
    static readonly ProductSource One=new(1,8,null," 甲 ","001",null,null,null,"1:6","500ml",0,1);
    static ProductVerdict Rule(ProductSource s)=>ProductRules.Evaluate([s],8)[0];
    [Fact] public void ExactCodeAndNoGuessedConversion(){
        var v=Rule(One);
        Assert.Equal("001",v.Code);Assert.Equal("甲",v.Name);Assert.Equal("个",v.Unit);
        Assert.Equal("500ml",v.Spec);Assert.Equal("Adopted",v.State);Assert.Contains("禁换算",v.Flags);
        Assert.Contains("分类缺失",v.Flags);
    }
    [Theory]
    [InlineData(null)][InlineData("")][InlineData("0L")][InlineData("500ML*6")][InlineData("500")]
    public void NoAmbiguousUnits(string? pure){var v=Rule(One with {pure=pure});Assert.Equal("Pending",v.State);Assert.Empty(v.Unit);}
    [Theory]
    [InlineData(1,1,"Archived")][InlineData(0,0,"Pending")][InlineData(0,2,"Pending")][InlineData(2,1,"Pending")][InlineData(0,null,"Pending")]
    public void Status(int deleted,int? check,string expected)=>Assert.Equal(expected,Rule(One with {delete=deleted,is_checked=check}).State);
    [Theory]
    [InlineData("","甲","1:4")][InlineData("x"," ","1:6")][InlineData("x","甲","1:0")][InlineData("x","甲","-")]
    public void Invalid(string code,string name,string ratio)=>Assert.Equal("Pending",Rule(One with {pcode=code,name=name,pack_rate=ratio}).State);
    [Fact] public void DuplicateKey()=>Assert.Throws<InvalidDataException>(()=>ProductRules.Evaluate([One,One],8));
    [Fact] public void ForeignCompany()=>Assert.Throws<InvalidDataException>(()=>ProductRules.Evaluate([One],7));
    [Fact] public void NameConflict()=>Assert.All(ProductRules.Evaluate([One,One with {id=2,pcode="xx",pure="2L"}],8),
        v=>{Assert.Contains("规格冲突",v.Flags);Assert.Equal("Pending",v.State);});
    [Fact] public void CodeConflict()=>Assert.All(ProductRules.Evaluate([One,One with {id=2,name="乙"}],8),
        v=>{Assert.Contains("同码不同名",v.Flags);Assert.Equal("Pending",v.State);});
}
