using System.Text.Json;
using OrderFlow.Application.Events;
using OrderFlow.Contracts.Events;
using OrderFlow.Domain.Abstractions;
using OrderFlow.Domain.Aggregates;

namespace OrderFlow.Infrastructure.Messaging;

public sealed class OrderSubmittedEventMapper : IIntegrationEventMapper
{
    public bool CanMap(IDomainEvent domainEvent) => domainEvent is OrderSubmittedDomainEvent;

    public IntegrationEventEnvelope Map(IDomainEvent domainEvent)
    {
        if (domainEvent is not OrderSubmittedDomainEvent evt)
            throw new InvalidOperationException($"Unsupported event type: {domainEvent.GetType().Name}");

        var integrationEvent = new OrderSubmittedIntegrationEvent(
            evt.OrderId, evt.CustomerEmail, evt.TotalAmount, evt.Currency, evt.Region, evt.OccurredAtUtc);

        return new IntegrationEventEnvelope(
            nameof(OrderSubmittedIntegrationEvent),
            JsonSerializer.Serialize(integrationEvent),
            evt.Region,
            evt.OccurredAtUtc);
    }
}