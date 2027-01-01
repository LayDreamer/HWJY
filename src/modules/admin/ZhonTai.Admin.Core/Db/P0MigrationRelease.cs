using System.Security.Cryptography;
using System.Text.Json;
using FreeSql;
using MySqlConnector;

namespace ZhonTai.Admin.Core.Db;

/// <summary>Release description. The manifest is the only source for forward migrations.</summary>
public sealed class P0MigrationManifest
{
    public List<P0MigrationManifestEntry> Migrations { get; set; } = [];

    public static P0MigrationManifest Load(string path)
    {
        var manifest = JsonSerializer.Deserialize<P0MigrationManifest>(File.ReadAllText(path), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });
        return manifest ?? throw new InvalidOperationException("P0 migration manifest is empty.");
    }

    public IReadOnlyList<P0MigrationManifestEntry> Forward(string root)
    {
        var entries = Migrations
            .Where(x => string.Equals(x.Provider, "MySql", StringComparison.OrdinalIgnoreCase)
                && string.Equals(x.Direction, "Forward", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (entries.Count == 0)
        {
            throw new InvalidOperationException("P0 migration manifest has no MySQL forward entries.");
        }

        var versions = new HashSet<string>(StringComparer.Ordinal);
        string previous = null;
        foreach (var entry in entries)
        {
            entry.Validate(root);
            if (!versions.Add(entry.Version))
            {
                throw new InvalidOperationException($"P0 migration manifest contains duplicate version {entry.Version}.");
            }
            if (string.CompareOrdinal(previous, entry.Version) >= 0 || entry.DependsOn == null ||
                entry.DependsOn.Any(dependency => dependency == entry.Version || !versions.Contains(dependency)))
            {
                throw new InvalidOperationException($"P0 migration {entry.Version} has a missing or out-of-order dependency.");
            }
            previous = entry.Version;
        }

        return entries;
    }
}

public sealed class P0MigrationManifestEntry
{
    public string Version { get; set; }
    public string Name { get; set; }
    public string Provider { get; set; }
    public string Direction { get; set; }
    public string Path { get; set; }
    public string Checksum { get; set; }
    public string RollbackPath { get; set; }
    public string RollbackChecksum { get; set; }
    public List<string> DependsOn { get; set; } = [];

    internal string VerifiedSql { get; private set; }

    public void Validate(string root)
    {
        if (string.IsNullOrWhiteSpace(Version) || string.IsNullOrWhiteSpace(Path) || string.IsNullOrWhiteSpace(Checksum))
        {
            throw new InvalidOperationException("A P0 migration entry is missing Version, Path, or Checksum.");
        }

        Path = ResolveLegacy(root, Path);
        if (RollbackPath != null) RollbackPath = ResolveLegacy(root, RollbackPath);
        VerifiedSql = ValidateFile(root, Path, Checksum, "migration");
        // Apply and Recover both use Forward. Renaming the approved .301 down file does
        // not make its verified bytes eligible for either operation.
        if (string.Equals(Checksum, P0MigrationExecutor.CatalogDown, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("PUB-01 rollback bytes cannot be used as a forward migration.");
    }

    public void ValidateRollback(string root)
    {
        if (string.IsNullOrWhiteSpace(RollbackPath) || string.IsNullOrWhiteSpace(RollbackChecksum))
        {
            throw new InvalidOperationException($"P0 migration {Version} has no approved rollback artifact.");
        }

        ValidateFile(root, RollbackPath, RollbackChecksum, "rollback");
    }

    // Pinned manifests retain their original bytes. Old packages still use their own files.
    private static string ResolveLegacy(string root, string file)
    {
        if (File.Exists(System.IO.Path.Combine(root, file))) return file;
        return file switch
        {
            "code-trace/001.down.sql" => "mysql/experiments/traceability/001.down.sql",
            "code-trace/001.up.sql" => "mysql/experiments/traceability/001.up.sql",
            "code-trace/lab.sql" => "mysql/experiments/traceability/lab.sql",
            "mysql/a04/unit.down.sql" => "mysql/experiments/product/units/unit.down.sql",
            "a04/unit.down.sql" => "experiments/product/units/unit.down.sql",
            "mysql/a04/unit.sql" => "mysql/experiments/product/units/unit.sql",
            "a04/unit.sql" => "experiments/product/units/unit.sql",
            "mysql/a05-local/stocktake.down.sql" => "mysql/experiments/inventory/stocktake.down.sql",
            "a05-local/stocktake.down.sql" => "experiments/inventory/stocktake.down.sql",
            "mysql/a05-local/stocktake.sql" => "mysql/experiments/inventory/stocktake.sql",
            "a05-local/stocktake.sql" => "experiments/inventory/stocktake.sql",
            "mysql/channel-local/channel.down.sql" => "mysql/experiments/channel/channel.down.sql",
            "channel-local/channel.down.sql" => "experiments/channel/channel.down.sql",
            "mysql/channel-local/channel.sql" => "mysql/experiments/channel/channel.sql",
            "channel-local/channel.sql" => "experiments/channel/channel.sql",
            "mysql/g2/messages.down.sql" => "mysql/experiments/messaging/messages.down.sql",
            "g2/messages.down.sql" => "experiments/messaging/messages.down.sql",
            "mysql/g2/messages.sql" => "mysql/experiments/messaging/messages.sql",
            "g2/messages.sql" => "experiments/messaging/messages.sql",
            "mysql/m02-local/main.down.sql" => "mysql/experiments/marketing/design/main.down.sql",
            "m02-local/main.down.sql" => "experiments/marketing/design/main.down.sql",
            "mysql/m02-local/main.sql" => "mysql/experiments/marketing/design/main.sql",
            "m02-local/main.sql" => "experiments/marketing/design/main.sql",
            _ => file
        };
    }

    private string ValidateFile(string root, string relativePath, string expectedChecksum, string artifactKind)
    {
        var fullRoot = System.IO.Path.GetFullPath(root);
        var file = System.IO.Path.GetFullPath(System.IO.Path.Combine(fullRoot, relativePath));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (System.IO.Path.IsPathRooted(relativePath) || relativePath.Split('/', '\\').Contains("..") ||
            !file.StartsWith(fullRoot + System.IO.Path.DirectorySeparatorChar, comparison) || !File.Exists(file))
        {
            throw new InvalidOperationException($"P0 {artifactKind} file is unavailable: {relativePath}.");
        }

        for (var part = file; part != fullRoot; part = System.IO.Path.GetDirectoryName(part))
            if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Linked migration path.");
        var bytes = File.ReadAllBytes(file);
        var checksum = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (!string.Equals(checksum, expectedChecksum, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"P0 {artifactKind} checksum mismatch for {Version}.");
        }
        using var text = new StreamReader(new MemoryStream(bytes), new System.Text.UTF8Encoding(false, true));
        return text.ReadToEnd();
    }
}

/// <summary>
/// Executes P0 releases through one dedicated MySQL session. MySQL named locks are session scoped,
/// so lock acquisition, history changes, DDL and release must never be split over pooled ADO calls.
/// </summary>
public sealed class P0MigrationExecutor
{
    private const string LockName = "admincore:p0-schema-migration";
    private const string CatalogVersion = "20261229.301";
    internal const string CatalogDown = "2923fd343c387e59ed6b76055164413028eed7ba7bf504f50cd8e910b67d6dbc";
    private readonly string _connectionString;
    private readonly string _manifestRoot;

    public P0MigrationExecutor(IFreeSql db, string manifestRoot)
        : this(db?.Ado.ConnectionString ?? throw new ArgumentNullException(nameof(db)), manifestRoot)
    {
    }

    public P0MigrationExecutor(string connectionString, string manifestRoot)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentException("A MySQL connection string is required.", nameof(connectionString));
        if (string.IsNullOrWhiteSpace(manifestRoot)) throw new ArgumentException("A manifest root is required.", nameof(manifestRoot));
        _connectionString = connectionString;
        _manifestRoot = System.IO.Path.GetFullPath(manifestRoot);
    }

    // Optional managed profile. Guards run on the same physical session, after GET_LOCK
    // and before even creating history. Existing installer entry points keep their guards.
    private readonly P0MigrationManifest _profile;
    private readonly Action<MySqlConnection> _guard;
    private readonly Action<MySqlConnection, string> _afterSql;

    public P0MigrationExecutor(string connectionString, string root, P0MigrationManifest profile,
        Action<MySqlConnection> guard, Action<MySqlConnection, string> afterSql) : this(connectionString, root)
    {
        _profile = profile ?? throw new ArgumentNullException(nameof(profile));
        _guard = guard ?? throw new ArgumentNullException(nameof(guard));
        _afterSql = afterSql;
    }

    /// <summary>Reads release state only; it never creates the migration history table.</summary>
    public P0MigrationPlan Plan(string manifestPath)
    {
        var entries = LoadForward(manifestPath);
        using var connection = OpenConnection();
        if (!HistoryExists(connection))
        {
            return new P0MigrationPlan(entries.Select(x => x.Version).ToArray(), entries.Select(x => x.Version).ToArray(), entries[^1].Version, entries[^1].Checksum, false);
        }

        var history = ReadHistory(connection);
        ValidateHistory(entries, history);
        var pending = entries.Where(entry => !history.TryGetValue(entry.Version, out var item) || !IsSucceeded(item)).Select(x => x.Version).ToArray();
        return new P0MigrationPlan(entries.Select(x => x.Version).ToArray(), pending, entries[^1].Version, entries[^1].Checksum, true);
    }

    /// <summary>Reads history and verifies the manifest target without mutating the database.</summary>
    public void Verify(string manifestPath)
    {
        var plan = Plan(manifestPath);
        if (!plan.HistoryExists || plan.PendingVersions.Count != 0)
        {
            throw new InvalidOperationException("P0 migration verification failed: the manifest target is not fully applied.");
        }
    }

    public P0MigrationApplyResult Apply(string manifestPath, string appliedBy)
    {
        var entries = LoadForward(manifestPath);
        using var connection = OpenConnection();
        using var lease = AcquireLock(connection);
        _guard?.Invoke(connection);
        EnsureHistory(connection);
        var history = ReadHistory(connection);
        ValidateHistory(entries, history);

        var applied = new List<string>();
        foreach (var entry in entries)
        {
            if (history.TryGetValue(entry.Version, out var existing) && IsSucceeded(existing))
            {
                continue;
            }

            InsertRunning(connection, entry, appliedBy);
            try
            {
                ExecuteNonQuery(connection, entry.VerifiedSql);
                _afterSql?.Invoke(connection, entry.Version);
                MarkSucceeded(connection, entry.Version, appliedBy);
                applied.Add(entry.Version);
            }
            catch (Exception exception)
            {
                MarkFailed(connection, entry.Version, _profile == null ? exception.Message : exception.GetType().Name);
                throw;
            }
        }

        return new P0MigrationApplyResult(applied, entries[^1].Version, entries[^1].Checksum, applied.Count == 0);
    }

    public void Rollback(string manifestPath, string version, string appliedBy)
    {
        var entry = LoadForward(manifestPath).SingleOrDefault(item => string.Equals(item.Version, version, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"P0 migration {version} is not an approved forward entry.");
        entry.ValidateRollback(_manifestRoot);
        // A renamed copy of the deployment-only artifact is not a generic rollback either.
        if (version == CatalogVersion || string.Equals(entry.RollbackChecksum, CatalogDown, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("PUB-01 rollback requires the stopped trial installer.");

        using var connection = OpenConnection();
        using var lease = AcquireLock(connection);
        _guard?.Invoke(connection);
        var history = ReadHistory(connection);
        if (history.ContainsKey(CatalogVersion))
            throw new InvalidOperationException("PUB-01 trial history cannot be rolled back by the generic release tool.");
        ValidateHistory([entry], history);
        if (!history.TryGetValue(version, out var current) || !IsSucceeded(current))
        {
            throw new InvalidOperationException($"P0 migration {version} is not eligible for rollback.");
        }

        ExecuteRollback(connection, entry, appliedBy);
    }

    /// <summary>Live witness from the Windows trial installer. Never sufficient without the database checks.</summary>
    public static bool IsCatalogRollbackWindowOpen(Guid serverUuid)
    {
        if (!OperatingSystem.IsWindows() ||
            !EventWaitHandle.TryOpenExisting($@"Local\PUB01-rollback-{serverUuid}", out var window)) return false;
        using (window) return window.WaitOne(0);
    }

    /// <summary>Only the local installer may roll back the catalog while the normal writer is locked.</summary>
    public void RollbackStoppedCatalog(MySqlConnection session, Guid serverUuid, string appPassword)
    {
        var settings = new MySqlConnectionStringBuilder(_connectionString);
        if (settings.Server != "127.0.0.1" || settings.Port != 33307 || settings.Database != "admincore_host" ||
            settings.UserID != "hwjy_migrate" || session.DataSource != settings.Server ||
            Convert.ToInt32(ExecuteScalar(session, """
                select @@server_uuid = @uuid and @@port = @port and @@datadir = '/var/lib/mysql/'
                   and @@lower_case_table_names = 1 and database() = 'admincore_host'
                   and current_user() = 'hwjy_migrate@%' and is_used_lock('hwjy_init') = connection_id()
                """, ("@uuid", serverUuid.ToString()), ("@port", settings.Port))) != 1)
            throw new InvalidOperationException("PUB-01 rollback session identity mismatch.");

        using var lease = AcquireLock(session);
        // Pin the approved trial chains independently of caller-supplied manifest checksums.
        var entries = ReadTrialManifest("pub01-main.json", "8DDA842C54C260D5CB22E3836EFE32F726298B59C4A855CBAB27B840B4F8A425");
        var logs = ReadTrialManifest("dev-log.json", "28AEFC4A0D7D7F0947C1E9173590129C3D98C048C19FB402AB876612F65DFA7E");
        CheckHistory(entries, ReadHistory(session));
        CheckHistory(logs, ReadHistory(session, logDatabase: true));

        // Prove MySQL itself refuses fresh application sessions. A missing grant, bad password
        // or network failure is not evidence that writers have been stopped.
        settings.UserID = "hwjy_app";
        settings.Password = appPassword;
        settings.Pooling = false;
        try
        {
            using var writer = new MySqlConnection(settings.ConnectionString);
            writer.Open();
            throw new InvalidOperationException("PUB-01 writer account must be locked.");
        }
        catch (MySqlException exception) when (exception.Number == 3118) { }

        if (Convert.ToInt32(ExecuteScalar(session, """
            select exists(select 1 from pub_catalog_item) or exists(select 1 from pub_catalog_audit)
              or exists(select 1 from base_role_permission
                        where PermissionId=726122930100010 or PermissionId between 726122930100020 and 726122930100027)
            """)) != 0)
            throw new InvalidOperationException("PUB-01 requires empty catalog, receipts and role assignments.");
        if (!IsCatalogRollbackWindowOpen(serverUuid))
            throw new InvalidOperationException("PUB-01 rollback requires the active stopped trial installer.");
        ExecuteRollback(session, entries[^1], "PUB-01");

        IReadOnlyList<P0MigrationManifestEntry> ReadTrialManifest(string file, string expected)
        {
            var content = File.ReadAllText(Path.Combine(_manifestRoot, file)).Replace("\r\n", "\n");
            if (Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(content))) != expected)
                throw new InvalidOperationException("PUB-01 rollback manifest mismatch.");
            return JsonSerializer.Deserialize<P0MigrationManifest>(content, JsonSerializerOptions.Web).Forward(_manifestRoot);
        }

        static void CheckHistory(IReadOnlyList<P0MigrationManifestEntry> entries, Dictionary<string, P0MigrationHistory> history)
        {
            ValidateHistory(entries, history);
            if (history.Count != entries.Count || entries.Any(entry => !history.ContainsKey(entry.Version)))
                throw new InvalidOperationException("PUB-01 rollback requires the exact applied migration history.");
        }
    }

    private void ExecuteRollback(MySqlConnection connection, P0MigrationManifestEntry entry, string appliedBy)
    {
        entry.ValidateRollback(_manifestRoot);
        // Execute precisely the bytes that were checked, including after waiting for a lock.
        var sql = File.ReadAllBytes(Path.Combine(_manifestRoot, entry.RollbackPath));
        if (!string.Equals(Convert.ToHexString(SHA256.HashData(sql)), entry.RollbackChecksum, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"P0 rollback checksum mismatch for {entry.Version}.");
        using var reader = new StreamReader(new MemoryStream(sql));
        ExecuteNonQuery(connection, reader.ReadToEnd());
        ExecuteNonQuery(connection, "update p0_schema_migration set Status = 'RolledBack', FinishedAt = utc_timestamp(), AppliedBy = @appliedBy, Error = null where Version = @version", ("@version", entry.Version), ("@appliedBy", appliedBy));
    }

    /// <summary>Controlled recovery replays an approved forward artifact after a recorded rollback.</summary>
    public void Recover(string manifestPath, string version, string appliedBy)
    {
        var entry = LoadForward(manifestPath).SingleOrDefault(item => string.Equals(item.Version, version, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"P0 migration {version} is not an approved forward entry.");

        using var connection = OpenConnection();
        using var lease = AcquireLock(connection);
        _guard?.Invoke(connection);
        EnsureHistory(connection);
        var history = ReadHistory(connection);
        if (!history.TryGetValue(version, out var current)
            || !string.Equals(current.Checksum, entry.Checksum, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(current.Status, "RolledBack", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"P0 migration {version} is not eligible for controlled recovery.");
        }

        try
        {
            ExecuteNonQuery(connection, entry.VerifiedSql);
            _afterSql?.Invoke(connection, version);
            MarkSucceeded(connection, version, appliedBy);
        }
        catch (Exception exception)
        {
            MarkFailed(connection, version, _profile == null ? exception.Message : exception.GetType().Name);
            throw;
        }
    }

    private IReadOnlyList<P0MigrationManifestEntry> LoadForward(string manifestPath) => (_profile ?? P0MigrationManifest.Load(manifestPath)).Forward(_manifestRoot);

    private MySqlConnection OpenConnection()
    {
        var connection = new MySqlConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private static IDisposable AcquireLock(MySqlConnection connection)
    {
        if (Convert.ToInt64(ExecuteScalar(connection, "select get_lock(@name, 0)", ("@name", LockName))) != 1)
        {
            throw new InvalidOperationException("Another P0 migration executor currently owns the database lock.");
        }
        return new MigrationLockLease(connection);
    }

    private static bool HistoryExists(MySqlConnection connection) => Convert.ToInt64(ExecuteScalar(connection, "select count(*) from information_schema.tables where table_schema = database() and table_name = 'p0_schema_migration'")) == 1;
    private static void EnsureHistory(MySqlConnection connection) => ExecuteNonQuery(connection, "create table if not exists p0_schema_migration (Id bigint not null auto_increment primary key, Version varchar(100) not null, Name varchar(200) not null, Checksum varchar(128) not null, Status varchar(20) not null, StartedAt datetime not null, FinishedAt datetime null, AppliedBy varchar(200) null, Error text null, unique key UX_p0_schema_migration_version (Version)) engine=InnoDB default charset=utf8mb4");

    private static Dictionary<string, P0MigrationHistory> ReadHistory(MySqlConnection connection, bool logDatabase = false)
    {
        using var command = new MySqlCommand(logDatabase
            ? "select Version, Checksum, Status from admincore_host_log.p0_schema_migration"
            : "select Version, Checksum, Status from p0_schema_migration", connection);
        using var reader = command.ExecuteReader();
        var result = new Dictionary<string, P0MigrationHistory>(StringComparer.Ordinal);
        while (reader.Read()) result.Add(reader.GetString(0), new P0MigrationHistory(reader.GetString(1), reader.GetString(2)));
        return result;
    }

    private static void ValidateHistory(IReadOnlyList<P0MigrationManifestEntry> entries, IReadOnlyDictionary<string, P0MigrationHistory> history)
    {
        foreach (var record in history)
        {
            var manifestEntry = entries.SingleOrDefault(x => string.Equals(x.Version, record.Key, StringComparison.Ordinal));
            if (manifestEntry is null)
            {
                if (!string.Equals(record.Value.Status, "Succeeded", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"P0 migration {record.Key} is {record.Value.Status} and requires controlled recovery.");
                }
                continue;
            }
            if (!string.Equals(record.Value.Checksum, manifestEntry.Checksum, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"P0 migration checksum changed for applied version {record.Key}.");
            }
            if (!IsSucceeded(record.Value))
            {
                throw new InvalidOperationException($"P0 migration {record.Key} is {record.Value.Status} and requires controlled recovery.");
            }
        }
    }

    private static bool IsSucceeded(P0MigrationHistory item) => string.Equals(item.Status, "Succeeded", StringComparison.OrdinalIgnoreCase);
    private static void InsertRunning(MySqlConnection connection, P0MigrationManifestEntry entry, string appliedBy) => ExecuteNonQuery(connection, "insert into p0_schema_migration (Version, Name, Checksum, Status, StartedAt, AppliedBy) values (@version, @name, @checksum, 'Running', utc_timestamp(), @appliedBy)", ("@version", entry.Version), ("@name", entry.Name), ("@checksum", entry.Checksum), ("@appliedBy", appliedBy));
    private static void MarkSucceeded(MySqlConnection connection, string version, string appliedBy) => ExecuteNonQuery(connection, "update p0_schema_migration set Status = 'Succeeded', FinishedAt = utc_timestamp(), AppliedBy = @appliedBy, Error = null where Version = @version", ("@version", version), ("@appliedBy", appliedBy));
    private static void MarkFailed(MySqlConnection connection, string version, string error) => ExecuteNonQuery(connection, "update p0_schema_migration set Status = 'Failed', FinishedAt = utc_timestamp(), Error = @error where Version = @version", ("@version", version), ("@error", error[..Math.Min(error.Length, 1900)]));

    private static object ExecuteScalar(MySqlConnection connection, string commandText, params (string Name, object Value)[] parameters)
    {
        using var command = CreateCommand(connection, commandText, parameters);
        return command.ExecuteScalar() ?? 0;
    }

    private static void ExecuteNonQuery(MySqlConnection connection, string commandText, params (string Name, object Value)[] parameters)
    {
        using var command = CreateCommand(connection, commandText, parameters);
        command.ExecuteNonQuery();
    }

    private static MySqlCommand CreateCommand(MySqlConnection connection, string commandText, IEnumerable<(string Name, object Value)> parameters)
    {
        var command = new MySqlCommand(commandText, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    private sealed class MigrationLockLease(MySqlConnection connection) : IDisposable
    {
        public void Dispose()
        {
            try { ExecuteScalar(connection, "select release_lock(@name)", ("@name", LockName)); }
            catch { /* Do not hide the original migration failure. */ }
        }
    }

    private sealed record P0MigrationHistory(string Checksum, string Status);
}

public sealed record P0MigrationPlan(IReadOnlyList<string> ManifestVersions, IReadOnlyList<string> PendingVersions, string TargetVersion, string TargetChecksum, bool HistoryExists);
public sealed record P0MigrationApplyResult(IReadOnlyList<string> AppliedVersions, string TargetVersion, string TargetChecksum, bool AlreadyApplied);
