namespace OrderFlow.Application.Messaging;

public sealed record OutboxDispatchMessage(
    string MessageId,
    string EventType,
    string Region,
    string Payload
);

public interface IOrderEventsPublisher
{
    Task PublishAsync(OutboxDispatchMessage message, CancellationToken cancellationToken = default);
}