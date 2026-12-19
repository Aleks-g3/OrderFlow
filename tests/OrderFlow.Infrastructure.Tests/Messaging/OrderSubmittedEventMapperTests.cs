using System.Text.Json;
using OrderFlow.Contracts.Events;
using OrderFlow.Domain.Aggregates;
using OrderFlow.Infrastructure.Messaging;
using Xunit;

namespace OrderFlow.Infrastructure.Tests.Messaging;

public sealed class OrderSubmittedEventMapperTests
{
    private readonly OrderSubmittedEventMapper _mapper = new();

    [Fact]
    public void Map_ValidEvent_ReturnsEnvelopeWithSerializedPayloadAndRegion()
    {
        var orderId = Guid.NewGuid();
        var occurredAt = new DateTime(2026, 12, 19, 10, 30, 0, DateTimeKind.Utc);
        var evt = new OrderSubmittedDomainEvent(orderId, "klient@firma.pl", 499.50m, "PLN", "EU", occurredAt);

        Assert.True(_mapper.CanMap(evt));
        var envelope = _mapper.Map(evt);

        Assert.Equal(nameof(OrderSubmittedIntegrationEvent), envelope.EventType);
        Assert.Equal("EU", envelope.Region);

        var payload = JsonSerializer.Deserialize<OrderSubmittedIntegrationEvent>(envelope.Payload);
        Assert.NotNull(payload);
        Assert.Equal(orderId, payload.OrderId);
        Assert.Equal(499.50m, payload.TotalAmount);
    }

    [Fact]
    public void Map_UnsupportedEvent_ThrowsInvalidOperationException() =>
        Assert.Throws<InvalidOperationException>(() => _mapper.Map(new DummyDomainEvent(DateTime.UtcNow)));
}