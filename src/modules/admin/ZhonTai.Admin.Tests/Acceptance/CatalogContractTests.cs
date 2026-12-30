using System;
using System.IO;
using System.Linq;
using Hwjy.Public;
using Hwjy.Public.Contracts;
using Xunit;
using ZhonTai.Admin.Core.Db;

namespace ZhonTai.Admin.Tests.Acceptance;

[Trait("P0Gate", "Required")]
public class CatalogContractTests
{
    [Fact]
    public void CandidateIsAnAppendOnlyExtensionOfTheDevelopmentManifest()
    {
        var root = Path.Combine(RepositoryBoundaryTests.RepositoryRoot, "database", "mysql");
        var baseline = P0MigrationManifest.Load(Path.Combine(root, "dev-main.json")).Forward(root);
        var candidate = P0MigrationManifest.Load(Path.Combine(root, "pub01-main.json")).Forward(root);
        Assert.Equal(baseline.Select(x => (x.Version, x.Checksum)), candidate.SkipLast(1).Select(x => (x.Version, x.Checksum)));
        Assert.Equal("20261229.301", candidate[^1].Version);
        Assert.Equal(baseline[^1].Version, Assert.Single(candidate[^1].DependsOn));
        candidate[^1].ValidateRollback(root);
        Assert.DoesNotContain("pub01", File.ReadAllText(Path.Combine(root, "manifest.json")), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("00081", "样例", "", true)]
    [InlineData("00081", "样例", "12 × 500 mL", true)]
    [InlineData("a", "样例", "", false)]
    [InlineData("123\n", "样例", "", false)]
    [InlineData("A_1", "  ", "", false)]
    [InlineData("A_1", "样例", "x\ny", false)]
    public void ValidateWithoutNumericCoercion(string code, string name, string spec, bool valid)
    {
        var dto = new CatalogEdit { Code = code, Name = name, Spec = spec };
        Assert.Equal(valid, new CatalogEditValidator().Validate(dto).IsValid);
        Assert.Equal(code, dto.Code);
    }
}
