using FreeSql;

namespace Hwjy.Messaging.Contracts;

public sealed record Message(string EventId, string EventType, int Version, string AggregateKey,
    string BusinessId, string Payload, string TraceId);

public interface IOutboxWriter
{
    // One immutable fan-out per event. Caller owns the already active main transaction.
    void Append(IUnitOfWork unit, Message message, params string[] consumers);
}

public interface IConsumer
{
    string Key { get; }
    bool Supports(string eventType, int version);
}

public interface ILocalConsumer : IConsumer
{
    // Only local writes via unit. Never commit or call remote services here.
    Task ApplyAsync(IUnitOfWork unit, Message message, CancellationToken cancellation);
}

public enum ExternalResult { Confirmed, Unknown, Rejected, CannotQuery }

public interface IExternalConsumer : IConsumer
{
    Task<ExternalResult> SubmitAsync(string requestId, Message message, CancellationToken cancellation);
    Task<ExternalResult> QueryAsync(string requestId, Message message, CancellationToken cancellation);
}

public sealed class BusinessRejectedException : Exception;
