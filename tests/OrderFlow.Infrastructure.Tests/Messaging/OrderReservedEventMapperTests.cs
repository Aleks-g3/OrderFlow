using System.Text.Json;
using OrderFlow.Contracts.Events;
using OrderFlow.Domain.Aggregates;
using OrderFlow.Infrastructure.Messaging;
using Xunit;

namespace OrderFlow.Infrastructure.Tests.Messaging;

public sealed class OrderReservedEventMapperTests
{
    private readonly OrderReservedEventMapper _mapper = new();

    [Fact]
    public void Map_ValidEvent_ReturnsEnvelopeWithSerializedPayloadAndRegion()
    {
        var orderId = Guid.NewGuid();
        var occurredAt = new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);
        var evt = new OrderReservedDomainEvent(orderId, "US", occurredAt);

        Assert.True(_mapper.CanMap(evt));
        var envelope = _mapper.Map(evt);

        Assert.Equal(nameof(OrderReservedIntegrationEvent), envelope.EventType);
        Assert.Equal("US", envelope.Region);

        var payload = JsonSerializer.Deserialize<OrderReservedIntegrationEvent>(envelope.Payload);
        Assert.NotNull(payload);
        Assert.Equal(orderId, payload.OrderId);
    }

    [Fact]
    public void Map_UnsupportedEvent_ThrowsInvalidOperationException() =>
        Assert.Throws<InvalidOperationException>(() => _mapper.Map(new DummyDomainEvent(DateTime.UtcNow)));
}