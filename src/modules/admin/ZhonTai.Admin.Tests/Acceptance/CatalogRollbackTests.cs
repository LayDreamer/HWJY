using System;
using System.IO;
using System.Text.Json;
using MySqlConnector;
using Xunit;
using ZhonTai.Admin.Core.Db;

namespace ZhonTai.Admin.Tests.Acceptance;

[Trait("P0Gate", "Required")]
public class CatalogRollbackTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GenericToolRejectsCatalogByVersionOrOriginalRollbackBytesBeforeOpeningDatabase(bool alias)
    {
        var root = Path.Combine(RepositoryBoundaryTests.RepositoryRoot, "database", "mysql");
        var manifest = P0MigrationManifest.Load(Path.Combine(root, "pub01-main.json"));
        var catalog = manifest.Migrations[^1];
        var category = manifest.Migrations[^2];
        // Keep either the version or the approved down bytes, never both.
        if (alias) catalog.Version = "20261229.999";
        else (catalog.RollbackPath, catalog.RollbackChecksum) = (category.RollbackPath, category.RollbackChecksum);
        var probe = Path.GetTempFileName();
        try
        {
            File.WriteAllText(probe, JsonSerializer.Serialize(manifest));
            var executor = new P0MigrationExecutor("invalid-test-endpoint", root);
            var error = Assert.Throws<InvalidOperationException>(() => executor.Rollback(probe, catalog.Version, "PUB-01"));
            Assert.Contains("requires the stopped trial installer", error.Message);
        }
        finally { File.Delete(probe); }
    }

    [Fact]
    public void RenamedCatalogRollbackIsRejectedByBothForwardEntryPoints()
    {
        var root = Path.Combine(RepositoryBoundaryTests.RepositoryRoot, "database", "mysql");
        var catalog = P0MigrationManifest.Load(Path.Combine(root, "pub01-main.json")).Migrations[^1];
        var probe = Directory.CreateTempSubdirectory("pub01-forward-");
        var sql = Path.Combine(probe.FullName, "renamed.sql");
        var manifest = Path.Combine(probe.FullName, "probe.json");
        try
        {
            File.Copy(Path.Combine(root, catalog.RollbackPath), sql);
            var entry = new P0MigrationManifestEntry
            {
                Version = "20261229.999", Provider = "MySql", Direction = "Forward",
                Path = "renamed.sql", Checksum = catalog.RollbackChecksum.ToUpperInvariant()
            };
            File.WriteAllText(manifest, JsonSerializer.Serialize(new P0MigrationManifest { Migrations = [entry] }));
            var executor = new P0MigrationExecutor("invalid-test-endpoint", probe.FullName);
            const string message = "rollback bytes cannot be used as a forward migration";
            Assert.Contains(message, Assert.Throws<InvalidOperationException>(() => executor.Apply(manifest, "PUB-01")).Message);
            Assert.Contains(message, Assert.Throws<InvalidOperationException>(() => executor.Recover(manifest, entry.Version, "PUB-01")).Message);
        }
        finally
        {
            File.Delete(manifest);
            File.Delete(sql);
            probe.Delete();
        }
    }

    [Fact]
    public void TrialRollbackRejectsAnUnrelatedSession()
    {
        using var session = new MySqlConnection();
        var executor = new P0MigrationExecutor(new MySqlConnectionStringBuilder { Server = "unrelated" }.ConnectionString,
            RepositoryBoundaryTests.RepositoryRoot);
        var error = Assert.Throws<InvalidOperationException>(() => executor.RollbackStoppedCatalog(session, Guid.Empty, ""));
        Assert.Contains("session identity mismatch", error.Message);
    }
}
