using FreeSql;
using MySqlConnector;
using Microsoft.Extensions.Configuration;
using ZhonTai.Admin.Core.Configs;

namespace ZhonTai.Admin.Core.Db;

/// <summary>
/// P0 发布库启动校验。关闭时不改变既有开发 CodeFirst 行为；开启时在任何结构同步或 Seed 前校验迁移记录。
/// </summary>
public sealed class P0SchemaGuardOptions
{
    public bool Enabled { get; set; }
    public string ManifestPath { get; set; }
    public string LogManifestPath { get; set; }
    public Guid ServerUuid { get; set; }
    public string Database { get; set; }
    public string Account { get; set; }
    public string LogDatabase { get; set; }
    public string LogAccount { get; set; }
    public string ExpectedVersion { get; set; }
    public string ExpectedChecksum { get; set; }
    /// <summary>Release-critical tables that must already exist; the guard never creates or repairs them.</summary>
    public string[] RequiredTables { get; set; } = ["base_user", "base_permission", "base_api", "base_task"];
}

public static class P0SchemaGuard
{
    public static void VerifyBeforeDatabaseInitialization(IConfiguration configuration, bool isProduction)
    {
        var options = configuration.GetSection("P0SchemaGuard").Get<P0SchemaGuardOptions>();
        var dbConfig = configuration.GetSection("DbConfig").Get<DbConfig>();

        ValidateConfiguration(options, dbConfig, isProduction);
        if (options?.Enabled != true)
        {
            return;
        }

        ValidateDatabaseConfig(dbConfig, "DbConfig");
        var log = dbConfig.Dbs?.SingleOrDefault(x => x.Key == "logdb");
        if (log == null || string.IsNullOrWhiteSpace(options.ManifestPath))
            throw new InvalidOperationException("P0 Schema Guard requires explicit release profiles.");

        // The original single-schema release is supported only as an explicit, pinned profile.
        var single = Path.GetFileName(options.ManifestPath) == "manifest.json";
        var trial = P0ReleasePreflight.Isolated(Path.GetFileName(options.ManifestPath));
        if (trial != null || Environment.GetEnvironmentVariable("HWJY_I01") != null)
        {
            if (trial == null || isProduction || Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") != "Development" ||
                Environment.GetEnvironmentVariable("HWJY_I01") != trial.Profile || options.Database != trial.Main ||
                options.Account != trial.User || options.LogDatabase != trial.Log || options.LogAccount != trial.Logger ||
                dbConfig.Dbs.Length != 1 || Path.GetFileName(options.LogManifestPath) != "dev-log.json")
                throw new InvalidOperationException("Isolated profile identity mismatch.");
            var primary = new MySqlConnectionStringBuilder(dbConfig.ConnectionString);
            var secondary = new MySqlConnectionStringBuilder(log.ConnectionString);
            if (secondary.Server != "127.0.0.1" || primary.Port != secondary.Port || secondary.SslMode != MySqlSslMode.Required)
                throw new InvalidOperationException("Isolated log connection rejected.");
        }
        else if (single && (options.Database != options.LogDatabase || options.LogManifestPath != options.ManifestPath)
            || !single && (string.Equals(options.Database, options.LogDatabase, StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileName(options.LogManifestPath) != "dev-log.json" ||
                Path.GetFileName(options.ManifestPath) is not ("dev-main.json" or "pub01-main.json" or "g2-main.json" or "main.v7.json")))
            throw new InvalidOperationException("P0 Schema Guard rejected database routing.");

        Verify(dbConfig, options.ManifestPath, options.Database, options.Account, options.RequiredTables ?? []);
        Verify(log, options.LogManifestPath, options.LogDatabase, options.LogAccount, ["base_login_log", "base_operation_log"]);

        void Verify(DbConfig db, string path, string name, string user, string[] tables)
        {
            var connection = new MySqlConnectionStringBuilder(db.ConnectionString) { Pooling = false };
            if (connection.Database != name || string.IsNullOrEmpty(user) || !user.StartsWith(connection.UserID + "@", StringComparison.Ordinal))
                throw new InvalidOperationException("P0 Schema Guard rejected database identity.");
            using var session = new MySqlConnection(connection.ConnectionString);
            session.Open();
            if (P0ReleasePreflight.Check(session, path, options.ServerUuid, name, user) != "Complete")
                throw new InvalidOperationException("P0 Schema Guard requires a complete release.");
            foreach (var table in tables)
            {
                using var cmd = new MySqlCommand("select count(*) from information_schema.tables where table_schema=database() and table_name=@table and table_type='BASE TABLE'", session);
                cmd.Parameters.AddWithValue("@table", table);
                if (Convert.ToInt64(cmd.ExecuteScalar()) != 1)
                    throw new InvalidOperationException($"P0 Schema Guard rejected database: required release table {table} is missing.");
            }
        }
    }

    /// <summary>Validates fail-fast production requirements without opening a database connection.</summary>
    public static void ValidateConfiguration(P0SchemaGuardOptions options, DbConfig dbConfig, bool isProduction)
    {
        if (!isProduction)
        {
            return;
        }

        if (options?.Enabled != true)
        {
            throw new InvalidOperationException("Production requires P0SchemaGuard.Enabled=true before database initialization.");
        }

        if (string.IsNullOrWhiteSpace(options.ManifestPath)
            && (string.IsNullOrWhiteSpace(options.ExpectedVersion) || string.IsNullOrWhiteSpace(options.ExpectedChecksum)))
        {
            throw new InvalidOperationException("Production P0 Schema Guard requires ManifestPath or an explicit expected version and checksum.");
        }

        ValidateDatabaseConfig(dbConfig, "DbConfig");
    }

    private static void ValidateDatabaseConfig(DbConfig dbConfig, string name)
    {
        if (dbConfig == null || dbConfig.Type != DataType.MySql || string.IsNullOrWhiteSpace(dbConfig.ConnectionString))
        {
            throw new InvalidOperationException($"Production {name} requires an explicit MySQL DbConfig.");
        }

        if (dbConfig.CreateDb || dbConfig.SyncStructure || dbConfig.SyncData || dbConfig.SyncUpdateData || dbConfig.GenerateData)
        {
            throw new InvalidOperationException($"Production {name} must disable createDb, syncStructure, syncData, syncUpdateData, and generateData.");
        }

        foreach (var child in dbConfig.Dbs ?? [])
        {
            ValidateDatabaseConfig(child, $"{name}.Dbs[{child.Key ?? "unknown"}]");
        }
    }

}
