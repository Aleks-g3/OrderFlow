using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OrderFlow.Application.Orders;
using OrderFlow.Contracts.Orders;
using OrderFlow.Infrastructure.Messaging;
using OrderFlow.Infrastructure.Persistence;
using Xunit;

namespace OrderFlow.Infrastructure.Tests.Persistence;

public sealed class OrderHandlersTimeTests
{
    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _now;

        public FixedTimeProvider(DateTimeOffset now) => _now = now;

        public override DateTimeOffset GetUtcNow() => _now;
    }

    [Fact]
    public async Task SubmitOrderHandler_UsesInjectedTimeProviderAndReturnsDomainStatus()
    {
        var options = new DbContextOptionsBuilder<OrdersDbContext>()
            .UseInMemoryDatabase($"OrderFlow_HandlersTime_{Guid.NewGuid():N}")
            .Options;

        await using var db = new OrdersDbContext(
            options,
            [
                new OrderSubmittedEventMapper(),
                new OrderReservedEventMapper(),
                new OrderCancelledEventMapper()
            ]);

        var fixedNow = new DateTimeOffset(2026, 12, 19, 12, 30, 0, TimeSpan.Zero);
        var handler = new SubmitOrderHandler(
            db,
            new FixedTimeProvider(fixedNow),
            NullLogger<SubmitOrderHandler>.Instance);

        var response = await handler.HandleAsync(
            new CreateOrderRequest(
                "klient@firma.pl", "EUR", "EU",
                [new CreateOrderItemDto(Guid.NewGuid(), 1, 10m)]));

        Assert.Equal("Submitted", response.Status);

        var outboxMessage = await db.OutboxMessages.SingleAsync();
        Assert.Equal(fixedNow.UtcDateTime, outboxMessage.OccurredAtUtc);
    }
}
