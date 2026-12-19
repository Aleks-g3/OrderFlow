using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using OrderFlow.Api.Auth;
using OrderFlow.Api.IntegrationTests.Messaging;
using OrderFlow.Application.Messaging;
using OrderFlow.Contracts.Orders;
using OrderFlow.Infrastructure.Outbox;
using OrderFlow.Infrastructure.Tests.Concurrency;
using Xunit;

namespace OrderFlow.Api.IntegrationTests;

[Collection(SqlServerCollection.Name)]
public sealed class OutboxRelayFailureTests : IAsyncLifetime
{
    private readonly IsolatedDatabaseScope _dbScope;
    private readonly OrderFlowApiFactory _factory;
    private readonly HttpClient _client;

    public OutboxRelayFailureTests(SqlServerFixture sqlFixture)
    {
        _dbScope = new IsolatedDatabaseScope(sqlFixture.ConnectionString);
        _factory = new OrderFlowApiFactory(() => _dbScope.ConnectionString);
        _client = _factory.CreateAuthenticatedClient("klient@firma.pl", OrderAuth.CustomerRole);
    }

    public Task InitializeAsync() => _dbScope.InitializeAsync();

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        await _dbScope.DisposeAsync();
    }

    [Fact]
    public async Task DispatchPendingAsync_WhenPublishFails_IncrementsRetryCountAndSchedulesRetry()
    {
        var response = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", "EUR", "EU",
            [new CreateOrderItemDto(Guid.NewGuid(), 1, 120m)]));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        var publisher = new FailingOrderEventsPublisher(_ => true);
        await using var db = _dbScope.CreateContext();
        var relay = new OutboxRelay(db, publisher);

        var dispatched = await relay.DispatchPendingAsync();
        Assert.Equal(0, dispatched);

        var row = await db.OutboxMessages.SingleAsync();
        Assert.Equal(1, row.RetryCount);
        Assert.Null(row.ProcessedAtUtc);
        Assert.Null(row.DeadLetteredAtUtc);
        Assert.NotNull(row.NextAttemptAtUtc);
        Assert.Null(row.ClaimedUntilUtc);
        Assert.Null(row.ClaimedBy);

        var secondDispatch = await relay.DispatchPendingAsync();
        Assert.Equal(0, secondDispatch);
        Assert.Equal(1, row.RetryCount);
    }

    [Fact]
    public async Task DispatchPendingAsync_WhenPublishSucceeds_MarksMessageAsProcessed()
    {
        var response = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", "EUR", "EU",
            [new CreateOrderItemDto(Guid.NewGuid(), 1, 120m)]));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        var publisher = new FailingOrderEventsPublisher(_ => false);
        await using var db = _dbScope.CreateContext();
        var relay = new OutboxRelay(db, publisher);

        var dispatched = await relay.DispatchPendingAsync();

        Assert.Equal(1, dispatched);
        Assert.Single(publisher.Published);

        await using var assertDb = _dbScope.CreateContext();
        var row = await assertDb.OutboxMessages.SingleAsync();
        Assert.NotNull(row.ProcessedAtUtc);
        Assert.Null(row.Error);
        Assert.Null(row.ClaimedUntilUtc);
        Assert.Null(row.ClaimedBy);
    }

    private sealed class CancellingOrderEventsPublisher : IOrderEventsPublisher
    {
        private readonly CancellationTokenSource _cts;

        public CancellingOrderEventsPublisher(CancellationTokenSource cts) => _cts = cts;

        public Task PublishAsync(OutboxDispatchMessage message, CancellationToken cancellationToken = default)
        {
            _cts.Cancel();
            throw new OperationCanceledException(_cts.Token);
        }
    }

    [Fact]
    public async Task DispatchPendingAsync_WhenCancellationRequested_DoesNotIncrementRetryCount()
    {
        var response = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", "EUR", "EU",
            [new CreateOrderItemDto(Guid.NewGuid(), 1, 120m)]));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        using var cts = new CancellationTokenSource();
        var publisher = new CancellingOrderEventsPublisher(cts);

        await using var db = _dbScope.CreateContext();
        var relay = new OutboxRelay(db, publisher);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            relay.DispatchPendingAsync(cancellationToken: cts.Token));

        await using var assertDb = _dbScope.CreateContext();
        var row = await assertDb.OutboxMessages.SingleAsync();
        Assert.Equal(0, row.RetryCount);
        Assert.Null(row.ProcessedAtUtc);
        Assert.Null(row.ClaimedUntilUtc);
        Assert.Null(row.ClaimedBy);
    }

    [Fact]
    public async Task DispatchPendingAsync_AfterMaxRetries_DeadLettersMessage()
    {
        var response = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", "EUR", "EU",
            [new CreateOrderItemDto(Guid.NewGuid(), 1, 120m)]));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        var publisher = new FailingOrderEventsPublisher(_ => true);

        for (var attempt = 0; attempt < OutboxRelay.MaxRetries; attempt++)
        {
            await using var db = _dbScope.CreateContext();
            var row = await db.OutboxMessages.SingleAsync();
            row.NextAttemptAtUtc = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();

            var relay = new OutboxRelay(db, publisher);
            Assert.Equal(0, await relay.DispatchPendingAsync());
        }

        await using var assertDb = _dbScope.CreateContext();
        var dead = await assertDb.OutboxMessages.SingleAsync();
        Assert.Equal(OutboxRelay.MaxRetries, dead.RetryCount);
        Assert.NotNull(dead.DeadLetteredAtUtc);
        Assert.Null(dead.ProcessedAtUtc);

        await using var retryDb = _dbScope.CreateContext();
        var retryRelay = new OutboxRelay(retryDb, publisher);
        Assert.Equal(0, await retryRelay.DispatchPendingAsync());
    }
}