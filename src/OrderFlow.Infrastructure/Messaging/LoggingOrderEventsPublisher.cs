using Microsoft.Extensions.Logging;
using OrderFlow.Application.Messaging;

namespace OrderFlow.Infrastructure.Messaging;

public sealed class LoggingOrderEventsPublisher : IOrderEventsPublisher
{
    private readonly ILogger<LoggingOrderEventsPublisher> _logger;

    public LoggingOrderEventsPublisher(ILogger<LoggingOrderEventsPublisher> logger) =>
        _logger = logger;

    public Task PublishAsync(OutboxDispatchMessage message, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _logger.LogInformation(
            "Published integration event {EventType} {MessageId} for region {Region}",
            message.EventType,
            message.MessageId,
            message.Region);

        return Task.CompletedTask;
    }
}