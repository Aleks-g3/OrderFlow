using OrderFlow.Domain.Abstractions;

namespace OrderFlow.Infrastructure.Tests.Messaging;

internal sealed record DummyDomainEvent(DateTime OccurredAtUtc) : IDomainEvent;
