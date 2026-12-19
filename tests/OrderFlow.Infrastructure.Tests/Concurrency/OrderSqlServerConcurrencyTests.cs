using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OrderFlow.Application.Orders;
using OrderFlow.Domain.Aggregates;
using OrderFlow.Domain.Policies;
using OrderFlow.Domain.ValueObjects;
using OrderFlow.Infrastructure.Persistence;
using Xunit;

namespace OrderFlow.Infrastructure.Tests.Concurrency;

[Collection(SqlServerCollection.Name)]
public sealed class OrderSqlServerConcurrencyTests : IAsyncLifetime
{
    private readonly IsolatedDatabaseScope _dbScope;

    public OrderSqlServerConcurrencyTests(SqlServerFixture fixture) =>
        _dbScope = new IsolatedDatabaseScope(fixture.ConnectionString);

    public Task InitializeAsync() => _dbScope.InitializeAsync();
    public Task DisposeAsync() => _dbScope.DisposeAsync();

    [Fact]
    public async Task SaveChangesAsync_WhenRowVersionChangedByAnotherContext_ThrowsDbUpdateConcurrencyException()
    {
        OrderId orderId;
        await using (var seedCtx = _dbScope.CreateContext())
        {
            var order = Order.CreateDraft(new Email("klient@firma.pl"), "PLN", "EU");
            order.AddItem(Guid.NewGuid(), 1, new Money(150m, "PLN"));
            order.Submit(OrderPolicies.NonEmptyOrder, DateTime.UtcNow);
            seedCtx.Orders.Add(order);
            await seedCtx.SaveChangesAsync();
            orderId = order.Id;
        }

        await using var ctxA = _dbScope.CreateContext();
        await using var ctxB = _dbScope.CreateContext();

        var orderA = await ctxA.Orders.FirstAsync(o => o.Id == orderId);
        var orderB = await ctxB.Orders.FirstAsync(o => o.Id == orderId);

        orderA.MarkReserved(DateTime.UtcNow);
        await ctxA.SaveChangesAsync();

        orderB.MarkReserved(DateTime.UtcNow);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => ctxB.SaveChangesAsync());
    }

    [Fact]
    public async Task SaveChangesAsync_WhenConcurrencyConflictOccurs_PreservesDomainEventsAndDetachesOutbox()
    {
        OrderId orderId;
        await using (var seedCtx = _dbScope.CreateContext())
        {
            var order = Order.CreateDraft(new Email("klient@firma.pl"), "EUR", "EU");
            order.AddItem(Guid.NewGuid(), 1, new Money(100m, "EUR"));
            order.Submit(OrderPolicies.NonEmptyOrder, DateTime.UtcNow);
            seedCtx.Orders.Add(order);
            await seedCtx.SaveChangesAsync();
            orderId = order.Id;
        }

        await using var ctxA = _dbScope.CreateContext();
        await using var ctxB = _dbScope.CreateContext();
        var orderA = await ctxA.Orders.FirstAsync(o => o.Id == orderId);
        var orderB = await ctxB.Orders.FirstAsync(o => o.Id == orderId);

        orderA.MarkReserved(DateTime.UtcNow);
        await ctxA.SaveChangesAsync();

        orderB.MarkReserved(DateTime.UtcNow);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => ctxB.SaveChangesAsync());

        Assert.IsType<OrderReservedDomainEvent>(Assert.Single(orderB.DomainEvents));
        Assert.DoesNotContain(
            ctxB.ChangeTracker.Entries<OutboxMessage>(),
            entry => entry.State == EntityState.Added);

        await using var assertCtx = _dbScope.CreateContext();
        Assert.Equal(2, await assertCtx.OutboxMessages.CountAsync());
    }

    [Fact]
    public async Task MarkOrderReservedHandler_AfterConcurrentReservation_IsIdempotent()
    {
        OrderId orderId;
        await using (var seedCtx = _dbScope.CreateContext())
        {
            var order = Order.CreateDraft(new Email("klient@firma.pl"), "EUR", "EU");
            order.AddItem(Guid.NewGuid(), 2, new Money(50m, "EUR"));
            order.Submit(OrderPolicies.NonEmptyOrder, DateTime.UtcNow);
            seedCtx.Orders.Add(order);
            await seedCtx.SaveChangesAsync();
            orderId = order.Id;
        }

        await using (var otherCtx = _dbScope.CreateContext())
        {
            var existing = await otherCtx.Orders.FirstAsync(o => o.Id == orderId);
            existing.MarkReserved(DateTime.UtcNow);
            await otherCtx.SaveChangesAsync();
        }

        await using var handlerCtx = _dbScope.CreateContext();
        var handler = new MarkOrderReservedHandler(
            handlerCtx,
            TimeProvider.System,
            NullLogger<MarkOrderReservedHandler>.Instance);
        await handler.HandleAsync(orderId.Value);

        await using var assertCtx = _dbScope.CreateContext();
        var reserved = await assertCtx.Orders.FirstAsync(o => o.Id == orderId);
        Assert.Equal(OrderStatus.Reserved, reserved.Status);
        Assert.Equal(2, await assertCtx.OutboxMessages.CountAsync());
    }
}