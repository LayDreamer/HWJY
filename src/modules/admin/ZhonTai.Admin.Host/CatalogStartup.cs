using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using MySqlConnector;
using ZhonTai.Admin.Core.Configs;
using ZhonTai.Admin.Core.Db;

internal static class CatalogStartup
{
    internal sealed class Rejected(string reason) : Exception(reason);

    // Report only safe configuration failures from this opt-in package. Never start after a failed check.
    internal static void Verify(IConfiguration configuration)
    {
        try { VerifyDatabases(configuration); }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or FormatException
            or MySqlException or IOException or JsonException or UnauthorizedAccessException)
        {
            // A provider exception or a path supplied by a manifest can contain local configuration.
            if (error is InvalidOperationException && Regex.IsMatch(error.Message,
                @"\AP0 migration checksum mismatch for [0-9]{8}\.[0-9]{3}\.\z"))
                throw new Rejected(error.Message);
            throw new Rejected($"PUB-01 database verification failed ({error.GetType().Name}).");
        }
    }

    private static void VerifyDatabases(IConfiguration configuration)
    {
        var config = configuration.GetSection("DbConfig").Get<DbConfig>();
        var log = config?.Dbs?.SingleOrDefault();
        if (log?.Key != "logdb") throw new Rejected("PUB-01 requires the dedicated log database.");
        var root = Path.GetFullPath("database/mysql");
        if (!Guid.TryParse(Environment.GetEnvironmentVariable("HWJY_PUB01_SERVER"), out var expectedServer)
            || expectedServer == Guid.Empty)
            throw new Rejected("PUB-01 database identity is invalid.");
        Check(config, "admincore_host", "pub01-main.json",
            ["base_user", "base_org", "base_role", "base_permission", "base_api", "base_task", "pub_catalog_item", "pub_catalog_audit"]);
        Check(log, "admincore_host_log", "dev-log.json", ["base_login_log", "base_operation_log"]);

        void Check(DbConfig db, string name, string manifest, string[] tables)
        {
            var connection = new MySqlConnectionStringBuilder(db.ConnectionString);
            if (db.Type != FreeSql.DataType.MySql || db.CreateDb || db.SyncStructure || db.SyncData || db.SyncUpdateData || db.GenerateData ||
                connection.Database != name || connection.Server != "db" || connection.Port != 33307)
                throw new Rejected("PUB-01 requires isolated, explicitly migrated databases.");
            using var session = new MySqlConnection(db.ConnectionString);
            session.Open();
            if (new MySqlCommand("select @@server_uuid", session).ExecuteScalar()?.ToString() != expectedServer.ToString())
                throw new Rejected("PUB-01 database identity mismatch.");
            var account = name == "admincore_host" ? "hwjy_app@%" : "hwjy_log@%";
            if (P0ReleasePreflight.Check(session, Path.Combine(root, manifest), expectedServer, name, account) != "Complete")
                throw new Rejected("PUB-01 requires complete migration history.");
            foreach (var table in tables)
            {
                using var check = new MySqlCommand("select count(*) from information_schema.tables where table_schema=database() and table_name=@name", session);
                check.Parameters.AddWithValue("@name", table);
                if (Convert.ToInt32(check.ExecuteScalar()) != 1)
                    throw new Rejected($"PUB-01 required table missing: {table}");
            }
        }
    }
}
