using OrderFlow.Domain.Abstractions;

namespace OrderFlow.Application.Events;

public sealed record IntegrationEventEnvelope(
    string EventType,
    string Payload,
    string Region,
    DateTime OccurredAtUtc
);

public interface IIntegrationEventMapper
{
    bool CanMap(IDomainEvent domainEvent);
    IntegrationEventEnvelope Map(IDomainEvent domainEvent);
}