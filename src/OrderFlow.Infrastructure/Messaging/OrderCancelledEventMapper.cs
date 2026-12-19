using System.Text.Json;
using OrderFlow.Application.Events;
using OrderFlow.Contracts.Events;
using OrderFlow.Domain.Abstractions;
using OrderFlow.Domain.Aggregates;

namespace OrderFlow.Infrastructure.Messaging;

public sealed class OrderCancelledEventMapper : IIntegrationEventMapper
{
    public bool CanMap(IDomainEvent domainEvent) => domainEvent is OrderCancelledDomainEvent;

    public IntegrationEventEnvelope Map(IDomainEvent domainEvent)
    {
        if (domainEvent is not OrderCancelledDomainEvent evt)
            throw new InvalidOperationException($"Unsupported event type: {domainEvent.GetType().Name}");

        var integrationEvent = new OrderCancelledIntegrationEvent(
            evt.OrderId, evt.Region, evt.Reason, evt.OccurredAtUtc);

        return new IntegrationEventEnvelope(
            nameof(OrderCancelledIntegrationEvent),
            JsonSerializer.Serialize(integrationEvent),
            evt.Region,
            evt.OccurredAtUtc);
    }
}