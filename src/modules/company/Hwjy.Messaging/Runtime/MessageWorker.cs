using FreeSql;
using Hwjy.Messaging.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ZhonTai.Admin.Core.Consts;

namespace Hwjy.Messaging;

public enum Failure { Transient, UnknownResult, Rejected, Format, MissingConsumer, Unsupported, Conflict, CannotQuery, Exhausted, Unexpected }

public sealed class MessagingOptions
{
    public bool Enabled { get; set; }
    public int BatchSize { get; set; } = 16;
    public int Parallelism { get; set; } = 4;
    public int IdleMs { get; set; } = 500;
    public int LeaseMs { get; set; } = 30000;
    public int RenewMs { get; set; } = 8000;
    public int MaxRetries { get; set; } = 5;
    public int BackoffMs { get; set; } = 1000;
    public int MaxBackoffMs { get; set; } = 60000;
    public int Delay(int attempt) => (int)Math.Min(MaxBackoffMs, (long)BackoffMs << Math.Clamp(attempt - 1, 0, 30));

    public void Validate()
    {
        if (BatchSize is < 1 or > 256 || Parallelism is < 1 or > 64 || IdleMs < 10 ||
            LeaseMs < 300 || RenewMs < 50 || RenewMs > LeaseMs / 3 || MaxRetries is < 0 or > 100 ||
            BackoffMs < 10 || MaxBackoffMs < BackoffMs)
            throw new ArgumentOutOfRangeException(nameof(MessagingOptions));
    }
}

public static class Registration
{
    public static void AddReliableMessaging(IServiceCollection services, IConfiguration config, bool workerMode,
        Func<IServiceProvider, IFreeSql>? database = null)
    {
        var settings = config.GetSection("ReliableMessaging").Get<MessagingOptions>() ?? new();
        settings.Validate();
        services.AddSingleton(settings);
        services.AddScoped(sp => new MessageStore(database?.Invoke(sp) ??
            sp.GetRequiredService<FreeSqlCloud>().Use(DbKeys.AdminDb), settings) { Scope = sp.GetService<ILocalQueueScope>() });
        services.AddScoped<IOutboxWriter>(sp => sp.GetRequiredService<MessageStore>());
        if (workerMode && settings.Enabled) services.AddHostedService<MessageWorker>();
    }
}

public sealed class MessageWorker(IServiceScopeFactory scopes, MessagingOptions settings,
    ILogger<MessageWorker> log) : BackgroundService
{
    private readonly string owner = Guid.NewGuid().ToString("N");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        log.LogInformation("Reliable polling started");
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var batch = scope.ServiceProvider.GetRequiredService<MessageStore>()
                    .Claim(owner, Math.Min(settings.BatchSize, settings.Parallelism));
                if (batch.Count > 0)
                {
                    await Parallel.ForEachAsync(batch, new ParallelOptions
                    {
                        MaxDegreeOfParallelism = settings.Parallelism,
                        CancellationToken = stoppingToken
                    }, Dispatch);
                    continue;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { log.LogError("Polling error {Kind}", e.GetType().Name); }
            await Task.Delay(settings.IdleMs, stoppingToken);
        }
    }

    private async ValueTask Dispatch(Lease lease, CancellationToken stopping)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<MessageStore>();
        using var active = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        var pulse = Heartbeat(store, lease, active);
        using var context = log.BeginScope("Delivery {Id} attempt {Attempt}", lease.Id, lease.Attempt);
        try
        {
            var m = lease.Message;
            if (lease.Attempt > settings.MaxRetries + 1) { Reject(Failure.Exhausted); return; }
            if (lease.Digest != MessageStore.Hash(m)) { Reject(Failure.Conflict); return; }
            var handlers = scope.ServiceProvider.GetServices<IConsumer>().Where(h => h.Key == lease.Consumer).ToList();
            if (handlers.Count != 1) { Reject(Failure.MissingConsumer); return; }
            var handler = handlers.Single();
            if (!handler.Supports(m.EventType, m.Version)) { Reject(Failure.Unsupported); return; }
            if (handler is IExternalConsumer remote)
            {
                var request = lease.RequestId ?? Guid.NewGuid().ToString("N");
                if (lease.RequestId == null && store.StartSubmission(lease, request) != 1) throw new LeaseLostException();
                active.Token.ThrowIfCancellationRequested();
                ExternalResult result;
                try
                {
                    result = lease.RequestId == null
                        ? await remote.SubmitAsync(request, m, active.Token)
                        : await remote.QueryAsync(request, m, active.Token);
                }
                catch (Exception) when (!active.IsCancellationRequested) { result = ExternalResult.Unknown; }
                if (result != ExternalResult.Confirmed)
                {
                    Reject(result switch
                    {
                        ExternalResult.Rejected => Failure.Rejected,
                        ExternalResult.CannotQuery => Failure.CannotQuery,
                        _ => Failure.UnknownResult
                    });
                    return;
                }
                await store.CommitAsync(lease, null, active.Token);
            }
            else if (handler is ILocalConsumer local && lease.RequestId == null)
                await store.CompleteAsync(lease, local, active.Token);
            else Reject(Failure.Conflict);
        }
        catch (LeaseLostException) { log.LogWarning("Lease rejected"); }
        catch (OperationCanceledException) when (active.IsCancellationRequested) { }
        catch (Exception e)
        {
            Reject(e switch
            {
                BusinessRejectedException => Failure.Rejected,
                ContentConflictException => Failure.Conflict,
                System.Text.Json.JsonException or FormatException => Failure.Format,
                TimeoutException or System.Data.Common.DbException { IsTransient: true } => Failure.Transient,
                _ => Failure.Unexpected
            });
        }
        finally { active.Cancel(); await pulse; }

        void Reject(Failure failure)
        {
            var affected = store.Fail(lease, failure);
            log.LogWarning("Delivery error {Reason}, changed {Count}", failure, affected);
        }
    }

    private async Task Heartbeat(MessageStore store, Lease lease, CancellationTokenSource active)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(settings.RenewMs));
            while (await timer.WaitForNextTickAsync(active.Token))
                if (store.Renew(lease) != 1) { active.Cancel(); break; }
        }
        catch (OperationCanceledException) when (active.IsCancellationRequested) { }
        catch (Exception e)
        {
            log.LogWarning("Lease renewal failed {Kind}", e.GetType().Name);
            active.Cancel();
        }
    }
}
