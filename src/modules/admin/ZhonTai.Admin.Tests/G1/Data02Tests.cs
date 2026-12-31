#nullable enable
using HWJY.Data;
using Xunit;

namespace ZhonTai.Admin.Tests.G1;

[Trait("P0Gate","Required"),Trait("Data02","Unit")]
public sealed class Data02Tests
{
    [Theory]
    [InlineData("NC", "Amount", "12.000000001", "InvalidNumber")]
    [InlineData("EAS", "Quantity", "2.0000", "PendingReview")]
    [InlineData("OA", "Parent", "0001", "PendingReview")]
    [InlineData("ETS", "BatchCode", "0001", "PendingReview")]
    public void OfflineFieldsKeepNativeTextAndRejectMistypedValues(string source,string key,string value,string reason)
    {
        var fields=new System.Collections.Generic.Dictionary<string,object> { [key]=value };
        System.Text.Json.JsonElement Document()=>System.Text.Json.JsonSerializer.SerializeToElement(new {
            Data=fields,Version=1,Id="1",Status="Active",BusinessDate="2026-01-01",From="",Until="",Original=""
        });
        var result=HWJY.Data.Data01.BatchFeed.FileFields(source,"fixture",Document());
        Assert.Equal(reason,result.Reason);
        if(reason=="PendingReview") Assert.Contains(value,result.Fields);
        fields[key]=1;
        Assert.Equal("FieldType",HWJY.Data.Data01.BatchFeed.FileFields(source,"fixture",Document()).Reason);
    }

    [Fact]
    public void ProjectionDigestBindsEachRowIncludingNullsTimeVersionsAndIssueIdentity()
    {
        var row=new ProjectionAudit.Row(1,2,3,"Updated","2026-12-01 00:00:00.000001","note","ND_Product","detail",
            new() {["unit"]="箱",["rate"]="12.00",["map"]=null});
        var digest=ProjectionAudit.Fingerprint(row);
        Assert.Equal(digest,ProjectionAudit.Fingerprint(row with {Fields=new(){["map"]=null,["rate"]="12.00",["unit"]="箱"}}));
        foreach(var other in new[]{row with{Id=2},row with{Observation=3},row with{Version=4},row with{Kind="Cancelled"},
            row with{Reason="ND_Other"},row with{Details="other"},row with{At="2026-12-01 00:00:00.000002"},
            row with{Fields=new(row.Fields){["rate"]="12.01"}},row with{Fields=new(row.Fields){["map"]=""}},
            row with{Fields=new(row.Fields){["unit"]="瓶"}}})
            Assert.NotEqual(digest,ProjectionAudit.Fingerprint(other));
    }
}
