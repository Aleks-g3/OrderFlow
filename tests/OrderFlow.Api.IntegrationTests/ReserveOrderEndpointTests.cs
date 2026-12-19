using System.Net;
using System.Net.Http.Json;
using OrderFlow.Api.Auth;
using OrderFlow.Contracts.Orders;
using OrderFlow.Infrastructure.Tests.Concurrency;
using Xunit;

namespace OrderFlow.Api.IntegrationTests;

[Collection(SqlServerCollection.Name)]
public sealed class ReserveOrderEndpointTests : IAsyncLifetime
{
    private readonly IsolatedDatabaseScope _dbScope;
    private readonly OrderFlowApiFactory _factory;
    private readonly HttpClient _ownerClient;
    private readonly HttpClient _adminClient;

    public ReserveOrderEndpointTests(SqlServerFixture sqlFixture)
    {
        _dbScope = new IsolatedDatabaseScope(sqlFixture.ConnectionString);
        _factory = new OrderFlowApiFactory(() => _dbScope.ConnectionString);
        _ownerClient = _factory.CreateAuthenticatedClient("klient@firma.pl", OrderAuth.CustomerRole);
        _adminClient = _factory.CreateAuthenticatedClient("admin@firma.pl", OrderAuth.AdminRole);
    }

    public Task InitializeAsync() => _dbScope.InitializeAsync();

    public async Task DisposeAsync()
    {
        _ownerClient.Dispose();
        _adminClient.Dispose();
        await _factory.DisposeAsync();
        await _dbScope.DisposeAsync();
    }

    private async Task<Guid> CreateOrderAsync()
    {
        var response = await _ownerClient.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", "EUR", "EU",
            [new CreateOrderItemDto(Guid.NewGuid(), 1, 20m)]));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        var accepted = await response.Content.ReadFromJsonAsync<OrderAcceptedResponse>();
        Assert.NotNull(accepted);
        return accepted.OrderId;
    }

    [Fact]
    public async Task ReserveOrder_AsAdmin_Returns204AndMarksOrderReserved()
    {
        var orderId = await CreateOrderAsync();

        var reserveResponse = await _adminClient.PostAsync($"/api/orders/{orderId}/reserve", content: null);
        Assert.Equal(HttpStatusCode.NoContent, reserveResponse.StatusCode);

        var getResponse = await _ownerClient.GetAsync($"/api/orders/{orderId}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var order = await getResponse.Content.ReadFromJsonAsync<OrderStatusResponse>();
        Assert.NotNull(order);
        Assert.Equal("Reserved", order.Status);
    }

    [Fact]
    public async Task ReserveOrder_AsCustomer_Returns403Forbidden()
    {
        var orderId = await CreateOrderAsync();

        var reserveResponse = await _ownerClient.PostAsync($"/api/orders/{orderId}/reserve", content: null);

        Assert.Equal(HttpStatusCode.Forbidden, reserveResponse.StatusCode);
    }

    [Fact]
    public async Task ReserveOrder_WithoutToken_Returns401Unauthorized()
    {
        var orderId = await CreateOrderAsync();
        using var anonymous = _factory.CreateClient();

        var reserveResponse = await anonymous.PostAsync($"/api/orders/{orderId}/reserve", content: null);

        Assert.Equal(HttpStatusCode.Unauthorized, reserveResponse.StatusCode);
    }

    [Fact]
    public async Task ReserveOrder_NonExistentId_AsAdmin_Returns404NotFound()
    {
        var reserveResponse = await _adminClient.PostAsync($"/api/orders/{Guid.NewGuid()}/reserve", content: null);

        Assert.Equal(HttpStatusCode.NotFound, reserveResponse.StatusCode);
    }
}
