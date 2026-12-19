using OrderFlow.Application.Messaging;

namespace OrderFlow.Api.IntegrationTests.Messaging;

public sealed class FailingOrderEventsPublisher : IOrderEventsPublisher
{
    private readonly Func<OutboxDispatchMessage, bool> _shouldFail;
    private readonly List<OutboxDispatchMessage> _published = [];

    public FailingOrderEventsPublisher(Func<OutboxDispatchMessage, bool> shouldFail) =>
        _shouldFail = shouldFail;

    public IReadOnlyList<OutboxDispatchMessage> Published => _published;

    public Task PublishAsync(OutboxDispatchMessage message, CancellationToken cancellationToken = default)
    {
        if (_shouldFail(message))
            throw new InvalidOperationException($"Simulated Service Bus failure for {message.MessageId}.");

        _published.Add(message);
        return Task.CompletedTask;
    }
}