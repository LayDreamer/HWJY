using Nanda.Segments;
using Xunit;

public class PlanTests
{
    internal static Plan Sample()
    {
        var scope = Plan.Catalog().ToDictionary(t => t.Name, t => new Domain(1, t.Name == "Company" ? 1 : 10001,
            t.Scope == "roster" || t.Name == "User" ? [1, 7] : null));
        return new("ccebe53b-e1fc-4fad-8f7a-1cd54168130c", 1, 1, 1, 1, scope, new());
    }

    [Fact]
    public void CatalogIsClosed()
    {
        var tables = Plan.Catalog();
        Assert.Equal(40, tables.Select(x => x.Name).Distinct().Count());
        Assert.Equal(275, tables.Sum(x => x.Fields.Count(f => f != "roster")));
        Assert.Equal(8, tables.Count(x => x.Scope == "roster"));
        Assert.All(tables, t => Assert.Equal("id", t.Pk));
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(501, 1, 1)]
    [InlineData(500, 10001, 1)]
    [InlineData(500, 1, 0)]
    public void HardLimits(int page, int width, int tasks) =>
        Assert.Throws<InvalidDataException>(() => new Limits(page, width, Rows: tasks).Check());

    [Fact]
    public void WindowsNeverOverlap()
    {
        var p = Sample();
        p.Scope["StockDetail"] = new(-1, 10000);
        var a = p.Parts().Where(x => x.Table.Name == "StockDetail").ToArray();
        Assert.Equal(2, a.Length);
        Assert.Equal(-1, a[0].Low);
        Assert.Equal(9998, a[0].High);
        Assert.Equal(9999, a[1].Low);
        Assert.Equal(10000, a[1].High);
    }

    [Fact]
    public void RosterIsMandatoryAndUnique()
    {
        var p = Sample();
        foreach (long[] bad in new long[][] { [], [1, 1], [0], [2, 20000] })
        {
            p.Scope["User"] = new(1, 10001, bad);
            Assert.Throws<InvalidDataException>(() => p.Parts().ToArray());
        }
    }

    [Fact]
    public void AuthorityIncludesVersionsAndMembership()
    {
        var p = Sample();
        var before = p.Fingerprint;
        Assert.NotEqual(before, (p with { TaskVersion = 2 }).Fingerprint);
        Assert.NotEqual(before, (p with { Revision = 2 }).Fingerprint);
        Assert.NotEqual(before, (p with { Instance = Guid.NewGuid().ToString() }).Fingerprint);
        p.Scope["User"] = new(1, 10001, [1]);
        Assert.NotEqual(before, p.Fingerprint);
        p.Scope.Remove("Winner");
        Assert.Throws<InvalidDataException>(() => p.Parts().ToArray());
    }
}
