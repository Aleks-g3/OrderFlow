using System.Text.Json;
using OrderFlow.Application.Events;
using OrderFlow.Contracts.Events;
using OrderFlow.Domain.Abstractions;
using OrderFlow.Domain.Aggregates;

namespace OrderFlow.Infrastructure.Messaging;

public sealed class OrderReservedEventMapper : IIntegrationEventMapper
{
    public bool CanMap(IDomainEvent domainEvent) => domainEvent is OrderReservedDomainEvent;

    public IntegrationEventEnvelope Map(IDomainEvent domainEvent)
    {
        if (domainEvent is not OrderReservedDomainEvent evt)
            throw new InvalidOperationException($"Unsupported event type: {domainEvent.GetType().Name}");

        var integrationEvent = new OrderReservedIntegrationEvent(evt.OrderId, evt.OccurredAtUtc);

        return new IntegrationEventEnvelope(
            nameof(OrderReservedIntegrationEvent),
            JsonSerializer.Serialize(integrationEvent),
            evt.Region,
            evt.OccurredAtUtc);
    }
}