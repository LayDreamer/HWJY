using MySqlConnector;
using ZhonTai.Admin.Core.Db;

if (args.FirstOrDefault() == "managed") return ManagedRelease.Run(args[1..]);
return await P0ReleaseCommand.RunAsync(args);

internal static class P0ReleaseCommand
{
    private const string ConnectionVariable = "ADMINCORE_RELEASE_MYSQL";

    public static Task<int> RunAsync(string[] args)
    {
        var action = args.FirstOrDefault(argument => !argument.StartsWith("--", StringComparison.Ordinal))?.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(action) || action is "help" or "--help" or "-h")
        {
            PrintHelp();
            return Task.FromResult(0);
        }

        if (action is not ("preflight" or "plan" or "verify" or "apply" or "rollback" or "recover"))
        {
            Console.Error.WriteLine("ERROR: Unknown action. Use help to list supported commands.");
            return Task.FromResult(2);
        }

        var confirm = args.Any(argument => string.Equals(argument, "--confirm", StringComparison.OrdinalIgnoreCase));
        var version = ReadOption(args, "--version");
        var sensitiveAction = action is "apply" or "rollback" or "recover";
        if (sensitiveAction && !confirm)
        {
            Console.Error.WriteLine($"ERROR: {action} requires the explicit --confirm flag; no database changes were made.");
            return Task.FromResult(2);
        }
        if (action is "rollback" or "recover" && string.IsNullOrWhiteSpace(version))
        {
            Console.Error.WriteLine($"ERROR: {action} requires --version <version>; no database changes were made.");
            return Task.FromResult(2);
        }

        if (args.Contains("--connection", StringComparer.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Use process injection only.");
            return Task.FromResult(2);
        }
        var connection = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(connection))
        {
            Console.Error.WriteLine($"ERROR: {action} requires {ConnectionVariable}.");
            return Task.FromResult(2);
        }

        var manifestPath = ReadOption(args, "--manifest") ?? FindDefaultManifest();

        try
        {
            manifestPath = Path.GetFullPath(manifestPath);
            if (!File.Exists(manifestPath)) throw new FileNotFoundException("P0 migration manifest was not found.");
            var manifestRoot = Path.GetDirectoryName(manifestPath) ?? throw new InvalidOperationException("P0 migration manifest has no parent directory.");
            _ = P0MigrationManifest.Load(manifestPath).Forward(manifestRoot);
            if (sensitiveAction)
            {
                var mode = action == "apply" ? ReadOption(args, "--mode") : action;
                if (action == "apply" && mode is not ("init" or "upgrade") ||
                    ReadOption(args, "--database") is not string target ||
                    ReadOption(args, "--profile") is not string profile)
                {
                    Console.Error.WriteLine("Use database.ps1 with an explicit profile, database and action.");
                    return Task.FromResult(2);
                }
                return Task.FromResult(ManagedRelease.Run([mode!, profile, target, version ?? "-", "yes",
                    args.Contains("--allow-experiment") ? "yes" : "no"], manifestPath));
            }

            var executor = new P0MigrationExecutor(connection, manifestRoot);
            switch (action)
            {
                case "preflight":
                    using (var session = new MySqlConnection(connection))
                    {
                        if (!Guid.TryParse(ReadOption(args, "--server-uuid"), out var uuid) || uuid == Guid.Empty ||
                            string.IsNullOrWhiteSpace(ReadOption(args, "--database")) || string.IsNullOrWhiteSpace(ReadOption(args, "--account")))
                            throw new InvalidOperationException("Missing expected identity.");
                        session.Open();
                        var phase = P0ReleasePreflight.Check(session, manifestPath, uuid, ReadOption(args, "--database")!,
                            ReadOption(args, "--account")!, ReadOption(args, "--approved-prefix"));
                        Console.WriteLine($"phase={phase}; status=read-only; complete={phase == "Complete"}");
                    }
                    break;
                case "plan":
                    var plan = executor.Plan(manifestPath);
                    Console.WriteLine($"historyExists={plan.HistoryExists}; current={(plan.HistoryExists && plan.PendingVersions.Count == 0 ? plan.TargetVersion : "not-at-target")}; target={plan.TargetVersion}; pending={string.Join(',', plan.PendingVersions)}; status=read-only");
                    break;
                case "verify":
                    executor.Verify(manifestPath);
                    Console.WriteLine("status=verified");
                    break;
            }
            return Task.FromResult(0);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(action == "preflight" ? $"Preflight rejected ({exception.GetType().Name})." :
                $"ERROR: {exception.GetType().Name}");
            return Task.FromResult(1);
        }
    }

    private static string? ReadOption(IReadOnlyList<string> args, string option)
    {
        for (var index = 0; index < args.Count - 1; index++)
        {
            if (string.Equals(args[index], option, StringComparison.OrdinalIgnoreCase)) return args[index + 1];
        }
        return null;
    }

    private static string FindDefaultManifest()
    {
        for (var directory = new DirectoryInfo(Directory.GetCurrentDirectory()); directory != null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "database", "mysql", "manifest.json");
            if (File.Exists(candidate)) return candidate;
        }
        return Path.Combine(Directory.GetCurrentDirectory(), "database", "mysql", "manifest.json");
    }

    private static void PrintHelp()
    {
        Console.WriteLine("Admin.Core P0 release tool (read-only by default)");
        Console.WriteLine("Commands: preflight --server-uuid UUID --database NAME --account USER@HOST [--approved-prefix VERSION] | plan | verify | apply --confirm | rollback --version <version> --confirm | recover --version <version> --confirm");
        Console.WriteLine($"Process variable: {ConnectionVariable}; no connection value is printed.");
        Console.WriteLine("Optional: --manifest <path>. Writes also require --profile NAME --database NAME and apply requires --mode init|upgrade. Prefer tools/database.ps1.");
    }
}
