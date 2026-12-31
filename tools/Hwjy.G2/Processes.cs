using System.Diagnostics;
using System.Reflection;
using FreeSql;
using Hwjy.Messaging;
using Hwjy.Messaging.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

internal static partial class Lab
{
    sealed class Local(string key, int fault = 0, Func<Task>? pause = null) : ILocalConsumer
    {
        public string Key => key;
        public bool Supports(string type, int version) => type == "test" && version == 1;
        public async Task ApplyAsync(IUnitOfWork unit, Message m, CancellationToken ct)
        {
            string id = m.EventId;
            if (fault == 1) throw new Injected();
            if (id.Contains("reject")) throw new BusinessRejectedException();
            if (id.Contains("badformat")) throw new FormatException();
            if (id.Contains("always") || id.Contains("recover") && int.Parse(Sql(
                "select attempt_count from pub_outbox where event_id=@p0 and consumer_key=@p1", id, key)) < 3)
                throw new TimeoutException();
            Db.Ado.ExecuteNonQuery(unit.GetOrBeginTransaction(false),
                "INSERT INTO g2_test_ledger VALUES(@id,@consumer,7,CONNECTION_ID())", new { id, consumer = key });
            if (fault == 2) throw new Injected();
            if (id.Contains("follow")) Store.Append(unit, Envelope(id.Replace("follow", "child")), "A");
            if (fault == 3) throw new Injected();
            if (pause != null) await pause();
            if (Mode == "cancel-in-flight")
            {
                Signal("executing-" + id);
                try { await Task.Delay(Timeout.Infinite, ct); }
                finally { if (ct.IsCancellationRequested) Signal("cancelled-" + id); }
            }
            if (Mode == "hold")
            {
                Signal("held-" + Environment.ProcessId);
                await Until(() => Signaled("go-" + Environment.ProcessId), "release");
            }
            ct.ThrowIfCancellationRequested();
        }
    }

    // Separate autocommit connection. The receipt survives even when the caller is killed.
    sealed class Remote : IExternalConsumer
    {
        public string Key => "remote";
        public bool Supports(string type, int version) => type == "test" && version == 1;
        public async Task<ExternalResult> SubmitAsync(string request, Message m, CancellationToken ct)
        {
            Sql("""
                INSERT INTO g2_test_remote VALUES(@p0,@p1,1,0,'accepted')
                ON DUPLICATE KEY UPDATE submits=submits+1
                """, request, m.EventId);
            if (Mode == "remoteKill") await Task.Delay(Timeout.Infinite, ct);
            throw new TimeoutException();
        }
        public Task<ExternalResult> QueryAsync(string request, Message m, CancellationToken ct)
        {
            Sql("UPDATE g2_test_remote SET queries=queries+1 WHERE request_id=@p0 AND event_id=@p1", request, m.EventId);
            if (m.EventId.Contains("timeout")) throw new TimeoutException();
            if (m.EventId.Contains("unknown")) return Task.FromResult(ExternalResult.Unknown);
            if (m.EventId.Contains("unavailable")) return Task.FromResult(ExternalResult.CannotQuery);
            var accepted = Sql("SELECT result FROM g2_test_remote WHERE request_id=@p0 AND event_id=@p1", request, m.EventId);
            return Task.FromResult(accepted == "accepted" ? ExternalResult.Confirmed : ExternalResult.Unknown);
        }
    }

    static async Task HostProcess(string scenario)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Logging.ClearProviders();
        var config = builder.Configuration.GetSection("ReliableMessaging");
        config["Enabled"] = (Mode != "disabled").ToString();
        config["LeaseMs"] = Options.LeaseMs.ToString();
        config["RenewMs"] = Options.RenewMs.ToString();
        config["MaxRetries"] = Options.MaxRetries.ToString();
        config["IdleMs"] = Options.IdleMs.ToString();
        config["BackoffMs"] = Options.BackoffMs.ToString();
        Registration.AddReliableMessaging(builder.Services, builder.Configuration, Mode != "api", _ => Db);
        builder.Services.AddScoped<IConsumer>(_ => new Local("A"));
        builder.Services.AddScoped<IConsumer>(_ => new Local("B"));
        builder.Services.AddScoped<IConsumer, Remote>();
        using var host = builder.Build();
        await host.StartAsync();
        var polling = host.Services.GetServices<IHostedService>().OfType<MessageWorker>().Count();
        Check(polling == (Mode is "api" or "disabled" ? 0 : 1), "polling registration");
        Signal("ready-" + scenario);
        await Console.In.ReadLineAsync();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        await host.StopAsync(stop.Token);
    }

    sealed class Child : IDisposable
    {
        readonly Process process;
        public int Id => process.Id;
        public Child(string mode, string scenario)
        {
            var start = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true
            };
            start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
            start.ArgumentList.Add(mode);
            start.ArgumentList.Add(scenario);
            start.Environment.Clear();
            foreach (string key in new[] { "PATH", "SYSTEMROOT", "TEMP", "TMP", "DOTNET_ROOT", "DOTNET_PROCESSOR_COUNT",
                                          "G2_PORT", "G2_UUID", "G2_APP", "G2_MARKER" })
                start.Environment[key] = Environment.GetEnvironmentVariable(key);
            process = Process.Start(start)!;
        }
        public void Interrupt()
        {
            Check(!process.HasExited, "child exited early");
            process.Kill();
            Check(process.WaitForExit(8000) && process.ExitCode != 0, "kill");
            Console.WriteLine($"interrupted pid={Id} exit={process.ExitCode}");
        }
        public void Dispose()
        {
            try
            {
                if (process.HasExited) return;
                process.StandardInput.WriteLine("stop");
                if (!process.WaitForExit(10000)) { Interrupt(); throw new InvalidOperationException("stop timeout"); }
                Check(process.ExitCode == 0, "worker stop");
                Console.WriteLine($"stopped pid={Id} exit=0");
            }
            finally { process.Dispose(); }
        }
    }
}
