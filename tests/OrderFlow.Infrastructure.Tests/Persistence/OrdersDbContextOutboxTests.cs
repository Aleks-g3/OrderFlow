using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OrderFlow.Application.Events;
using OrderFlow.Contracts.Events;
using OrderFlow.Domain.Aggregates;
using OrderFlow.Domain.Policies;
using OrderFlow.Domain.ValueObjects;
using OrderFlow.Infrastructure.Messaging;
using OrderFlow.Infrastructure.Persistence;
using Xunit;

namespace OrderFlow.Infrastructure.Tests.Persistence;

public sealed class OrdersDbContextOutboxTests
{
    private static OrdersDbContext CreateInMemoryContext(params IIntegrationEventMapper[] mappers)
    {
        var options = new DbContextOptionsBuilder<OrdersDbContext>()
            .UseInMemoryDatabase($"OrderFlow_OutboxTests_{Guid.NewGuid():N}")
            .Options;

        return new OrdersDbContext(options, mappers);
    }

    [Fact]
    public async Task SaveChangesAsync_WhenOrderSubmitted_WritesOutboxMessageAndClearsDomainEvents()
    {
        await using var db = CreateInMemoryContext(
            new OrderSubmittedEventMapper(),
            new OrderReservedEventMapper(),
            new OrderCancelledEventMapper());

        var order = Order.CreateDraft(new Email("Klient@Firma.PL"), "eur", "eu");
        order.AddItem(Guid.NewGuid(), 2, new Money(125.50m, "EUR"));
        order.Submit(OrderPolicies.NonEmptyOrder, new DateTime(2026, 12, 19, 1, 0, 0, DateTimeKind.Utc));

        db.Orders.Add(order);
        await db.SaveChangesAsync();

        Assert.Empty(order.DomainEvents);
        var msg = await db.OutboxMessages.SingleAsync();
        Assert.Equal(nameof(OrderSubmittedIntegrationEvent), msg.EventType);
        Assert.Equal("EU", msg.Region);

        var payload = JsonSerializer.Deserialize<OrderSubmittedIntegrationEvent>(msg.Payload);
        Assert.NotNull(payload);
        Assert.Equal(order.Id.Value, payload.OrderId);
    }

    [Fact]
    public void SaveChanges_WhenOrderSubmitted_WritesOutboxMessageAndClearsDomainEvents()
    {
        using var db = CreateInMemoryContext(
            new OrderSubmittedEventMapper(),
            new OrderReservedEventMapper(),
            new OrderCancelledEventMapper());

        var order = Order.CreateDraft(new Email("klient@firma.pl"), "EUR", "EU");
        order.AddItem(Guid.NewGuid(), 1, new Money(100m, "EUR"));
        order.Submit(OrderPolicies.NonEmptyOrder, new DateTime(2026, 12, 19, 1, 0, 0, DateTimeKind.Utc));

        db.Orders.Add(order);
        db.SaveChanges();

        Assert.Empty(order.DomainEvents);
        var msg = db.OutboxMessages.Single();
        Assert.Equal(nameof(OrderSubmittedIntegrationEvent), msg.EventType);
    }

    [Fact]
    public async Task SaveChangesAsync_WhenOrderMarkedReserved_WritesOrderReservedOutboxMessage()
    {
        await using var db = CreateInMemoryContext(
            new OrderSubmittedEventMapper(),
            new OrderReservedEventMapper(),
            new OrderCancelledEventMapper());

        var order = Order.CreateDraft(new Email("klient@firma.pl"), "EUR", "EU");
        order.AddItem(Guid.NewGuid(), 1, new Money(200m, "EUR"));
        order.Submit(OrderPolicies.NonEmptyOrder, DateTime.UtcNow);
        db.Orders.Add(order);
        await db.SaveChangesAsync();

        db.OutboxMessages.RemoveRange(await db.OutboxMessages.ToListAsync());
        await db.SaveChangesAsync();

        var reservedAt = new DateTime(2026, 12, 19, 1, 5, 0, DateTimeKind.Utc);
        order.MarkReserved(reservedAt);
        await db.SaveChangesAsync();

        Assert.Empty(order.DomainEvents);
        var msg = await db.OutboxMessages.SingleAsync();
        Assert.Equal(nameof(OrderReservedIntegrationEvent), msg.EventType);
        Assert.Equal(reservedAt, msg.OccurredAtUtc);
    }

    [Fact]
    public async Task SaveChangesAsync_WhenOrderCancelled_WritesOrderCancelledOutboxMessage()
    {
        await using var db = CreateInMemoryContext(
            new OrderSubmittedEventMapper(),
            new OrderReservedEventMapper(),
            new OrderCancelledEventMapper());

        var order = Order.CreateDraft(new Email("klient@firma.pl"), "EUR", "EU");
        order.AddItem(Guid.NewGuid(), 1, new Money(200m, "EUR"));
        order.Submit(OrderPolicies.NonEmptyOrder, DateTime.UtcNow);
        db.Orders.Add(order);
        await db.SaveChangesAsync();

        db.OutboxMessages.RemoveRange(await db.OutboxMessages.ToListAsync());
        await db.SaveChangesAsync();

        var cancelledAt = new DateTime(2026, 12, 19, 1, 10, 0, DateTimeKind.Utc);
        order.Cancel("Brak towaru", cancelledAt);
        await db.SaveChangesAsync();

        Assert.Empty(order.DomainEvents);
        var msg = await db.OutboxMessages.SingleAsync();
        Assert.Equal(nameof(OrderCancelledIntegrationEvent), msg.EventType);
        Assert.Equal(cancelledAt, msg.OccurredAtUtc);

        var payload = JsonSerializer.Deserialize<OrderCancelledIntegrationEvent>(msg.Payload);
        Assert.NotNull(payload);
        Assert.Equal("Brak towaru", payload.Reason);
    }

    [Fact]
    public async Task SaveChangesAsync_CalledTwiceWithoutNewDomainEvents_DoesNotDuplicateOutboxMessages()
    {
        await using var db = CreateInMemoryContext(
            new OrderSubmittedEventMapper(),
            new OrderReservedEventMapper(),
            new OrderCancelledEventMapper());

        var order = Order.CreateDraft(new Email("klient@firma.pl"), "EUR", "EU");
        order.AddItem(Guid.NewGuid(), 1, new Money(120m, "EUR"));
        order.Submit(OrderPolicies.NonEmptyOrder, DateTime.UtcNow);
        db.Orders.Add(order);
        await db.SaveChangesAsync();

        var entriesSecond = await db.SaveChangesAsync();
        Assert.Equal(0, entriesSecond);
        Assert.Equal(1, await db.OutboxMessages.CountAsync());
    }

    [Fact]
    public async Task SaveChangesAsync_WhenMapperMissing_ThrowsAndLeavesOutboxEmpty()
    {
        await using var db = CreateInMemoryContext(new OrderReservedEventMapper());

        var order = Order.CreateDraft(new Email("klient@firma.pl"), "EUR", "EU");
        order.AddItem(Guid.NewGuid(), 1, new Money(50m, "EUR"));
        order.Submit(OrderPolicies.NonEmptyOrder, DateTime.UtcNow);
        db.Orders.Add(order);

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Empty(await db.OutboxMessages.ToListAsync());
        Assert.Single(order.DomainEvents);
    }
}