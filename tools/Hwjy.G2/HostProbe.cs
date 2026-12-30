using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text.Json;
using MySqlConnector;

internal static partial class Lab
{
    // Exercise the real composition root with an empty scheduler and an unregistered probe.
    static async Task HostProbe()
    {
        var dir = Path.GetFullPath(Env("PRIVATE"));
        var exe = Path.GetFullPath("src/modules/admin/ZhonTai.Admin.Host/bin/Release/net10.0/ZhonTai.Admin.Host.dll");
        Check(Count("base_task") == 0 && Count("pub_outbox", "due_at IS NOT NULL") == 0, "host isolation");
        string root = Path.GetFullPath("database/mysql");
        new ZhonTai.Admin.Core.Db.P0MigrationExecutor(Connection, root).Verify(Path.Combine(root, "g2-main.json"));
        var logConnection = new MySqlConnectionStringBuilder(Connection) { Database = "hwjy_g2_log_test" };
        new ZhonTai.Admin.Core.Db.P0MigrationExecutor(logConnection.ConnectionString, root).Verify(Path.Combine(root, "dev-log.json"));
        Check(Count("information_schema.tables", "table_schema=database() AND table_name IN ('base_user','base_permission','base_api','base_task','pub_outbox','pub_inbox')") == 6 &&
            Count("information_schema.tables", "table_schema='hwjy_g2_log_test' AND table_name='base_login_log'") == 1, "split tables");
        var port = Enumerable.Range(34380, 20).Except(IPGlobalProperties.GetIPGlobalProperties()
            .GetActiveTcpListeners().Select(x => x.Port)).First();
        var url = $"http://127.0.0.1:{port}";
        string Cs(string db) => $"Server=127.0.0.1;Port={Env("PORT")};Database={db};User ID=g2_app;Password={Env("APP")};SslMode=Required";
        var logDb = new { key = "logdb", type = "MySql", connectionString = Cs("hwjy_g2_log_test"),
            assemblyNames = new[] { "ZhonTai.Admin" }, includeEntityDbs = new[] { "Log" }, excludeEntityDbs = Array.Empty<string>(),
            createDb = false, syncStructure = false, syncData = false, syncUpdateData = false, generateData = false };
        var db = new { key = "admindb", type = "MySql", connectionString = Cs("hwjy_g2_test"),
            assemblyNames = new[] { "ZhonTai.Admin" }, includeEntityDbs = Array.Empty<string>(), excludeEntityDbs = new[] { "Log" },
            createDb = false, syncStructure = false, syncData = false, syncUpdateData = false, generateData = false, dbs = new[] { logDb } };
        var path = Path.Combine(dir, "appsettings.json");
        using var unit = Db.CreateUnitOfWork();
        unit.GetOrBeginTransaction();
        Store.Append(unit, Envelope("host-probe"), "unregistered");
        unit.Commit();
        foreach (var (worker, enabled) in new[] { (false, false), (false, true), (true, false), (true, true) })
        {
            var config = new
            {
                AppSettings = new { useConfigCenter = true, configCenterPath = dir },
                Kestrel = new { Endpoints = new { Default = new { Url = url }, Grpc = new { Url = "http://127.0.0.1:0", Protocols = "Http2" } } },
                AppConfig = new { assemblyNames = new[] { "ZhonTai.Admin" }, urls = new[] { url }, corUrls = Array.Empty<string>(),
                    varifyCode = new { enable = false }, healthChecks = new { enable = true } },
                DbConfig = db, CacheConfig = new { type = 0 }, RpcConfig = new { grpc = new { enable = false } },
                JwtConfig = new { securityKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(48)), issuer = "lab", audience = "lab" },
                P0SchemaGuard = new { enabled = true, serverUuid = Env("UUID"),
                    manifestPath = Path.Combine(root, "g2-main.json"), logManifestPath = Path.Combine(root, "dev-log.json"),
                    database = "hwjy_g2_test", logDatabase = "hwjy_g2_log_test", account = "g2_app@%", logAccount = "g2_app@%" },
                ReliableMessaging = new { enabled, idleMs = 50 }
            };
            var info = new ProcessStartInfo("dotnet") { WorkingDirectory = dir, UseShellExecute = false,
                CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
            info.ArgumentList.Add(exe);
            if (worker) info.ArgumentList.Add("--worker");
            info.Environment.Clear();
            foreach (var key in new[] { "PATH", "SYSTEMROOT", "TEMP", "TMP", "DOTNET_ROOT", "DOTNET_PROCESSOR_COUNT" })
                info.Environment[key] = Environment.GetEnvironmentVariable(key);
            info.Environment["DOTNET_STARTUP_HOOKS"] = typeof(StartupHook).Assembly.Location;
            info.Environment["ADMINCORE_CONFIGCENTER_PATH"] = dir;
            info.Environment["DOTNET_ENVIRONMENT"] = "G2Isolated";
            info.Environment["ASPNETCORE_ENVIRONMENT"] = "G2Isolated";
            using var process = new Process { StartInfo = info };
            bool started = false;
            try
            {
                File.WriteAllText(path, JsonSerializer.Serialize(config));
                started = process.Start();
                var stderr = process.StandardError.ReadToEndAsync();
                var stdout = process.StandardOutput.ReadToEndAsync();
                using var http = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
                    { Timeout = TimeSpan.FromSeconds(2) };
                var clock = Stopwatch.StartNew();
                do
                {
                    if (process.HasExited)
                    {
                        var errors = (await stderr) + (await stdout);
                        var types = System.Text.RegularExpressions.Regex.Matches(errors, @"\b[A-Za-z.]+Exception\b|\bat [A-Za-z0-9._]+|\w+.cs:line [0-9]+");
                        throw new InvalidOperationException("Host exited: " + string.Join(",", types.Select(t => t.Value).Distinct().Take(14)));
                    }
                    Check(clock.Elapsed.TotalSeconds < 25, "host readiness");
                    try
                    {
                        string body = await http.GetStringAsync(url + "/health/ready");
                        if (body.Contains("database-admindb") && body.Contains("database-logdb")) break;
                    }
                    catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { }
                    await Task.Delay(100);
                } while (true);
                foreach (var route in new[] { "/api/admin/nanda/runs", "/api/admin/catalog/scope" })
                {
                    using var response = await http.GetAsync(url + route);
                    Check((int)response.StatusCode == 404, "disabled route " + route);
                }
                Report("isolation", $"G1=404 PUB=404 worker={worker} enabled={enabled}");
                if (worker && enabled) await Until(() => Status("host-probe") == "NeedsReview", "active host");
                else
                {
                    for (int i = 0; i < 12; i++)
                    {
                        Check(!process.HasExited && Status("host-probe") == "Pending", "unintended polling");
                        await Task.Delay(50);
                    }
                }
                Report("T17", $"Admin.Host pid={process.Id} port={port} ready=main+log worker={worker} enabled={enabled} probe={Status("host-probe")}");
            }
            finally
            {
                if (started)
                {
                    Check(!process.HasExited, "Host exited before stop");
                    await process.StandardInput.WriteLineAsync("stop");
                    Check(process.WaitForExit(60000) && process.ExitCode == 0, "Host shutdown");
                    Report("shutdown", $"Admin.Host pid={process.Id} exit=0");
                }
                File.Delete(path);
            }
        }
        Check(Sql("SELECT last_error_code FROM pub_outbox WHERE event_id='host-probe'") == "MissingConsumer", "host dispatch");
    }
}
