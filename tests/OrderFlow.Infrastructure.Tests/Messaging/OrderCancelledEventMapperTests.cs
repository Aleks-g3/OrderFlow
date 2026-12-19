using System.Text.Json;
using OrderFlow.Contracts.Events;
using OrderFlow.Domain.Aggregates;
using OrderFlow.Infrastructure.Messaging;
using Xunit;

namespace OrderFlow.Infrastructure.Tests.Messaging;

public sealed class OrderCancelledEventMapperTests
{
    private readonly OrderCancelledEventMapper _mapper = new();

    [Fact]
    public void Map_ValidEvent_ReturnsEnvelopeWithSerializedPayloadAndRegion()
    {
        var orderId = Guid.NewGuid();
        var occurredAt = new DateTime(2026, 12, 19, 11, 0, 0, DateTimeKind.Utc);
        var evt = new OrderCancelledDomainEvent(orderId, "US", "Customer request", occurredAt);

        Assert.True(_mapper.CanMap(evt));
        var envelope = _mapper.Map(evt);

        Assert.Equal(nameof(OrderCancelledIntegrationEvent), envelope.EventType);
        Assert.Equal("US", envelope.Region);

        var payload = JsonSerializer.Deserialize<OrderCancelledIntegrationEvent>(envelope.Payload);
        Assert.NotNull(payload);
        Assert.Equal("Customer request", payload.Reason);
    }

    [Fact]
    public void Map_UnsupportedEvent_ThrowsInvalidOperationException() =>
        Assert.Throws<InvalidOperationException>(() => _mapper.Map(new DummyDomainEvent(DateTime.UtcNow)));
}