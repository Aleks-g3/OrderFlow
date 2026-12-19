using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OrderFlow.Api.Auth;
using OrderFlow.Contracts.Events;
using OrderFlow.Contracts.Orders;
using OrderFlow.Domain.ValueObjects;
using OrderFlow.Infrastructure.Tests.Concurrency;
using Xunit;

namespace OrderFlow.Api.IntegrationTests;

[Collection(SqlServerCollection.Name)]
public sealed class SubmitOrderEndpointTests : IAsyncLifetime
{
    private readonly IsolatedDatabaseScope _dbScope;
    private readonly OrderFlowApiFactory _factory;
    private readonly HttpClient _client;

    public SubmitOrderEndpointTests(SqlServerFixture sqlFixture)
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
    public async Task PostOrders_ValidRequest_Returns202AcceptedAndWritesOutboxMessage()
    {
        var request = new CreateOrderRequest(
            "klient@firma.pl", "EUR", "EU",
            [new CreateOrderItemDto(Guid.NewGuid(), 2, 125.50m)]);

        var response = await _client.PostAsJsonAsync("/api/orders", request);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<OrderAcceptedResponse>();
        Assert.NotNull(body);
        Assert.Equal("Submitted", body.Status);

        await using var db = _dbScope.CreateContext();
        Assert.True(await db.Orders.AnyAsync(o => o.Id == OrderId.From(body.OrderId)));

        var outbox = await db.OutboxMessages.SingleAsync();
        Assert.Equal(nameof(OrderSubmittedIntegrationEvent), outbox.EventType);
        var payload = JsonSerializer.Deserialize<OrderSubmittedIntegrationEvent>(outbox.Payload);
        Assert.Equal(body.OrderId, payload?.OrderId);
    }

    [Fact]
    public async Task PostOrders_WithoutToken_Returns401Unauthorized()
    {
        using var anonymous = _factory.CreateClient();

        var response = await anonymous.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", "EUR", "EU",
            [new CreateOrderItemDto(Guid.NewGuid(), 1, 10m)]));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task PostOrders_CustomerForDifferentEmail_Returns403Forbidden()
    {
        using var otherCustomer = _factory.CreateAuthenticatedClient("ktos@firma.pl", OrderAuth.CustomerRole);

        var response = await otherCustomer.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", "EUR", "EU",
            [new CreateOrderItemDto(Guid.NewGuid(), 1, 10m)]));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("EURO", "EU", 10.0)]
    [InlineData("EUR", "12345678901234567", 10.0)]
    [InlineData("EUR", "EU", -5.0)]
    public async Task PostOrders_InvalidRequest_Returns400ValidationProblem(
        string currency,
        string region,
        double unitPrice)
    {
        var response = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", currency, region,
            [new CreateOrderItemDto(Guid.NewGuid(), 1, (decimal)unitPrice)]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostOrders_NullItem_Returns400ValidationProblem()
    {
        var response = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", "EUR", "EU",
            [null!]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostOrders_WhenAcceptancePolicyFails_Returns422UnprocessableEntity()
    {
        var response = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", "USD", "US",
            [new CreateOrderItemDto(Guid.NewGuid(), 1, 25_000.01m)]));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task PostOrders_LineTotalAboveSupportedRange_Returns400ValidationProblem()
    {
        var response = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", "EUR", "EU",
            [new CreateOrderItemDto(Guid.NewGuid(), int.MaxValue, 1_000_000_000_000m)]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}