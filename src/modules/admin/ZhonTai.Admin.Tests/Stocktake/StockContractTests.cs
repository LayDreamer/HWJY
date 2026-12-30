#nullable enable
using System.Text.Json;
using HWJY.Marketing.Stocktake;
using Xunit;

namespace ZhonTai.Admin.Tests.Stocktake;

[Trait("P0Gate", "Required"), Trait("Stocktake", "Domain")]
public sealed class StockContractTests
{
    [Fact]
    public void AbsentJsonQuantityIsNotAnExplicitZero()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        const string blank = """{"mode":"batch","unit":"瓶"}""";
        const string empty = """{"mode":"batch","unit":"瓶","quantity":null}""";
        const string zero = """{"mode":"batch","unit":"瓶","quantity":0}""";
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CountLine>(blank, options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CountLine>(empty, options));
        Assert.Equal(0, JsonSerializer.Deserialize<CountLine>(zero, options)!.Quantity);
    }

    [Fact]
    public void SharedSyntheticContractMatchesProductPackagingAndReconciliation()
    {
        using var data = typeof(StockContractTests).Assembly.GetManifestResourceStream("A05.contract.json");
        Assert.NotNull(data);
        using var document = JsonDocument.Parse(data);
        var root = document.RootElement;
        Assert.True(root.GetProperty("sampleOnly").GetBoolean());
        var request = root.GetProperty("a04").GetProperty("input");
        var mapping = root.GetProperty("a04").GetProperty("output");
        var recognition = root.GetProperty("a03").GetProperty("output");
        var packRequest = root.GetProperty("a03").GetProperty("input");
        var sample = root.GetProperty("a05");
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var plan = sample.GetProperty("plan").Deserialize<Plan>(options)!;
        var lines = sample.GetProperty("lines").Deserialize<CountLine[]>(options)!;
        string Field(JsonElement item, string name) => item.GetProperty(name).GetString()!;
        int Number(JsonElement item, string name) => item.GetProperty(name).GetInt32();
        var org = Field(request, "orgId");
        var subject = Field(request, "subjectId");
        var snapshot = StockRules.Freeze(plan, subject, org);
        Assert.Equal(Field(request, "sourceInstance"), snapshot.SourceInstance);
        Assert.Equal(Field(request, "sourceKey"), snapshot.SourceKey);
        Assert.Equal(Field(request, "productCode"), plan.ProductCode);
        Assert.Equal(Field(request, "batchId"), plan.BatchId);
        Assert.Equal(Field(request, "occurredAt"), plan.Cutoff);
        Assert.Equal(Field(request, "unit"), lines[0].Unit);
        Assert.Equal(Number(request, "quantity"), lines[0].Quantity);
        Assert.Equal(Field(mapping, "productId"), snapshot.ProductId);
        Assert.Equal(Field(mapping, "mappingVersion"), snapshot.MappingVersion);
        Assert.Equal(Field(mapping, "unitRuleVersion"), snapshot.UnitRuleVersion);
        Assert.Equal(Field(mapping, "standardUnit"), snapshot.StandardUnit);
        Assert.Equal(Field(mapping, "validFrom"), snapshot.ValidFrom);
        Assert.Equal(Field(mapping, "validUntil"), snapshot.ValidUntil);
        Assert.Equal(Field(mapping, "evidenceRef"), snapshot.EvidenceRef);
        Assert.Equal(Field(mapping, "status"), snapshot.SourceStatus);
        Assert.Equal(org, Field(packRequest, "orgId"));
        Assert.Equal(subject, Field(packRequest, "subjectId"));
        Assert.Equal(Field(packRequest, "codeAlias"), Field(recognition, "codeId"));
        Assert.Equal(Field(packRequest, "occurredAt"), plan.Cutoff);
        Assert.Equal(Field(recognition, "productId"), snapshot.ProductId);
        Assert.Equal(Field(recognition, "batchId"), plan.BatchId);
        Assert.Equal(Field(recognition, "relationVersion"), snapshot.RelationVersion);
        Assert.Equal(Field(recognition, "evidenceRef"), snapshot.EvidenceRef);
        Assert.Equal(Field(recognition, "rootCodeId"), lines[0].Code);
        Assert.Equal(recognition.GetProperty("observedAt").GetDateTimeOffset(), request.GetProperty("occurredAt").GetDateTimeOffset());
        var report = new ReportInput(org, "30", 1, lines, plan.EvidenceRef, "");
        var count = StockRules.Count(plan, snapshot, report, null);
        var bottle = StockRules.Count(plan, snapshot, report with
        {
            Lines = [new CountLine("code", 1, "瓶", Field(packRequest, "codeAlias"))]
        }, null);
        var id = Assert.Single(bottle.PhysicalIds);
        Assert.Equal(Field(recognition, "physicalItemId"), id);
        Assert.Contains(id, count.PhysicalIds);
        Assert.Equal(Number(mapping, "standardQuantity"), count.Coded);
        var expected = sample.GetProperty("expectedAfterIndependentApproval");
        Assert.Equal(Number(expected, "batch"), count.Batch);
        Assert.Equal(Number(expected, "coded"), count.Coded);
        Assert.Equal(Number(expected, "uncoded"), count.Uncoded);
        Assert.Equal(Number(expected, "total"), count.Total);
        Assert.Equal(Number(expected, "book"), snapshot.Book);
        Assert.Equal(Number(expected, "nanda"), snapshot.Nanda);
        Assert.Equal(Number(expected, "etsCodes"), snapshot.EtsCodes);
        Assert.Equal(Number(expected, "etsComparable"), snapshot.EtsComparable);
        Assert.Equal(Number(expected, "shipped"), snapshot.Shipped);
        var result = StockRules.Compare(plan, snapshot, count, true);
        Assert.Equal(Number(expected, "afterCutoff"), result.AfterCutoff);
        Assert.Equal(expected.GetProperty("eligible").GetBoolean(), result.Eligible);
    }
}
