using System.Net;
using System.Net.Http.Json;
using OrderFlow.Api.Auth;
using OrderFlow.Contracts.Orders;
using OrderFlow.Infrastructure.Tests.Concurrency;
using Xunit;

namespace OrderFlow.Api.IntegrationTests;

[Collection(SqlServerCollection.Name)]
public sealed class GetOrderByIdEndpointTests : IAsyncLifetime
{
    private readonly IsolatedDatabaseScope _dbScope;
    private readonly OrderFlowApiFactory _factory;
    private readonly HttpClient _client;

    public GetOrderByIdEndpointTests(SqlServerFixture sqlFixture)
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
    public async Task GetOrderById_AfterCreate_Returns200OkWithETagAndSupportsIfMatchCancel()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "Klient@Firma.PL", "EUR", "EU",
            [new CreateOrderItemDto(Guid.NewGuid(), 2, 125.50m)]));
        Assert.Equal(HttpStatusCode.Accepted, createResponse.StatusCode);

        var accepted = await createResponse.Content.ReadFromJsonAsync<OrderAcceptedResponse>();
        Assert.NotNull(accepted);

        var getResponse = await _client.GetAsync($"/api/orders/{accepted.OrderId}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var etag = getResponse.Headers.ETag?.Tag;
        Assert.False(string.IsNullOrWhiteSpace(etag));

        var missingIfMatch = await _client.PostAsJsonAsync(
            $"/api/orders/{accepted.OrderId}/cancel", new CancelOrderRequest("Brak"));
        Assert.Equal((HttpStatusCode)428, missingIfMatch.StatusCode);

        var cancelReq = new HttpRequestMessage(HttpMethod.Post, $"/api/orders/{accepted.OrderId}/cancel")
        {
            Content = JsonContent.Create(new CancelOrderRequest("Anulowane przez klienta"))
        };
        cancelReq.Headers.TryAddWithoutValidation("If-Match", etag);

        var cancelResponse = await _client.SendAsync(cancelReq);
        Assert.Equal(HttpStatusCode.NoContent, cancelResponse.StatusCode);
    }

    [Fact]
    public async Task GetOrderById_NonExistentId_Returns404NotFound()
    {
        var response = await _client.GetAsync($"/api/orders/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetOrderById_WithoutToken_Returns401Unauthorized()
    {
        using var anonymous = _factory.CreateClient();

        var response = await anonymous.GetAsync($"/api/orders/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetOrderById_OtherCustomer_Returns403Forbidden()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", "EUR", "EU",
            [new CreateOrderItemDto(Guid.NewGuid(), 1, 20m)]));
        Assert.Equal(HttpStatusCode.Accepted, createResponse.StatusCode);
        var accepted = await createResponse.Content.ReadFromJsonAsync<OrderAcceptedResponse>();
        Assert.NotNull(accepted);

        using var otherCustomer = _factory.CreateAuthenticatedClient("ktos@firma.pl", OrderAuth.CustomerRole);
        var response = await otherCustomer.GetAsync($"/api/orders/{accepted.OrderId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CancelOrder_OtherCustomer_Returns403Forbidden()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", "EUR", "EU",
            [new CreateOrderItemDto(Guid.NewGuid(), 1, 20m)]));
        Assert.Equal(HttpStatusCode.Accepted, createResponse.StatusCode);
        var accepted = await createResponse.Content.ReadFromJsonAsync<OrderAcceptedResponse>();
        Assert.NotNull(accepted);

        using var otherCustomer = _factory.CreateAuthenticatedClient("ktos@firma.pl", OrderAuth.CustomerRole);
        var cancelResponse = await otherCustomer.PostAsJsonAsync(
            $"/api/orders/{accepted.OrderId}/cancel", new CancelOrderRequest("PrÃ³ba anulowania"));

        Assert.Equal(HttpStatusCode.Forbidden, cancelResponse.StatusCode);
    }

    [Fact]
    public async Task GetOrderById_Admin_CanReadAnyOrder()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", "EUR", "EU",
            [new CreateOrderItemDto(Guid.NewGuid(), 1, 20m)]));
        Assert.Equal(HttpStatusCode.Accepted, createResponse.StatusCode);
        var accepted = await createResponse.Content.ReadFromJsonAsync<OrderAcceptedResponse>();
        Assert.NotNull(accepted);

        using var admin = _factory.CreateAuthenticatedClient("admin@firma.pl", OrderAuth.AdminRole);
        var response = await admin.GetAsync($"/api/orders/{accepted.OrderId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CancelOrder_EmptyReason_Returns400ValidationProblem()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", "EUR", "EU",
            [new CreateOrderItemDto(Guid.NewGuid(), 1, 20m)]));
        Assert.Equal(HttpStatusCode.Accepted, createResponse.StatusCode);
        var accepted = await createResponse.Content.ReadFromJsonAsync<OrderAcceptedResponse>();
        Assert.NotNull(accepted);

        var getResponse = await _client.GetAsync($"/api/orders/{accepted.OrderId}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var etag = getResponse.Headers.ETag?.Tag;
        Assert.False(string.IsNullOrWhiteSpace(etag));

        var cancelRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/orders/{accepted.OrderId}/cancel")
        {
            Content = JsonContent.Create(new CancelOrderRequest("   "))
        };
        cancelRequest.Headers.TryAddWithoutValidation("If-Match", etag);

        var cancelResponse = await _client.SendAsync(cancelRequest);

        Assert.Equal(HttpStatusCode.BadRequest, cancelResponse.StatusCode);
    }

    [Fact]
    public async Task CancelOrder_WithWildcardIfMatch_Returns204NoContent()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", "EUR", "EU",
            [new CreateOrderItemDto(Guid.NewGuid(), 1, 20m)]));
        Assert.Equal(HttpStatusCode.Accepted, createResponse.StatusCode);
        var accepted = await createResponse.Content.ReadFromJsonAsync<OrderAcceptedResponse>();
        Assert.NotNull(accepted);

        var cancelRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/orders/{accepted.OrderId}/cancel")
        {
            Content = JsonContent.Create(new CancelOrderRequest("Anulowane"))
        };
        cancelRequest.Headers.TryAddWithoutValidation("If-Match", "*");

        var cancelResponse = await _client.SendAsync(cancelRequest);

        Assert.Equal(HttpStatusCode.NoContent, cancelResponse.StatusCode);
    }

    [Fact]
    public async Task CancelOrder_WithMultipleIfMatchTagsIncludingCurrent_Returns204NoContent()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", "EUR", "EU",
            [new CreateOrderItemDto(Guid.NewGuid(), 1, 20m)]));
        Assert.Equal(HttpStatusCode.Accepted, createResponse.StatusCode);
        var accepted = await createResponse.Content.ReadFromJsonAsync<OrderAcceptedResponse>();
        Assert.NotNull(accepted);

        var getResponse = await _client.GetAsync($"/api/orders/{accepted.OrderId}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var etag = getResponse.Headers.ETag?.Tag;
        Assert.False(string.IsNullOrWhiteSpace(etag));

        var cancelRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/orders/{accepted.OrderId}/cancel")
        {
            Content = JsonContent.Create(new CancelOrderRequest("Anulowane"))
        };
        cancelRequest.Headers.TryAddWithoutValidation("If-Match", $"\"AAAA\", {etag}");

        var cancelResponse = await _client.SendAsync(cancelRequest);

        Assert.Equal(HttpStatusCode.NoContent, cancelResponse.StatusCode);
    }

    [Fact]
    public async Task CancelOrder_WithStaleIfMatch_Returns412WithCurrentETag()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", "EUR", "EU",
            [new CreateOrderItemDto(Guid.NewGuid(), 1, 20m)]));
        Assert.Equal(HttpStatusCode.Accepted, createResponse.StatusCode);
        var accepted = await createResponse.Content.ReadFromJsonAsync<OrderAcceptedResponse>();
        Assert.NotNull(accepted);

        var getResponse = await _client.GetAsync($"/api/orders/{accepted.OrderId}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var staleEtag = getResponse.Headers.ETag?.Tag;
        Assert.False(string.IsNullOrWhiteSpace(staleEtag));

        using var admin = _factory.CreateAuthenticatedClient("admin@firma.pl", OrderAuth.AdminRole);
        var reserveResponse = await admin.PostAsync($"/api/orders/{accepted.OrderId}/reserve", content: null);
        Assert.Equal(HttpStatusCode.NoContent, reserveResponse.StatusCode);
        var currentEtag = reserveResponse.Headers.ETag?.Tag;
        Assert.False(string.IsNullOrWhiteSpace(currentEtag));
        Assert.NotEqual(staleEtag, currentEtag);

        var cancelRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/orders/{accepted.OrderId}/cancel")
        {
            Content = JsonContent.Create(new CancelOrderRequest("Anulowane"))
        };
        cancelRequest.Headers.TryAddWithoutValidation("If-Match", staleEtag);

        var cancelResponse = await _client.SendAsync(cancelRequest);

        Assert.Equal(HttpStatusCode.PreconditionFailed, cancelResponse.StatusCode);
        Assert.Equal(currentEtag, cancelResponse.Headers.ETag?.Tag);
    }

    [Fact]
    public async Task GetOrderById_WithWeakIfNoneMatch_Returns304NotModified()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            "klient@firma.pl", "EUR", "EU",
            [new CreateOrderItemDto(Guid.NewGuid(), 1, 20m)]));
        Assert.Equal(HttpStatusCode.Accepted, createResponse.StatusCode);
        var accepted = await createResponse.Content.ReadFromJsonAsync<OrderAcceptedResponse>();
        Assert.NotNull(accepted);

        var getResponse = await _client.GetAsync($"/api/orders/{accepted.OrderId}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var etag = getResponse.Headers.ETag?.Tag;
        Assert.False(string.IsNullOrWhiteSpace(etag));

        var conditionalRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/orders/{accepted.OrderId}");
        conditionalRequest.Headers.TryAddWithoutValidation("If-None-Match", $"W/{etag}");

        var notModifiedResponse = await _client.SendAsync(conditionalRequest);

        Assert.Equal(HttpStatusCode.NotModified, notModifiedResponse.StatusCode);
    }

    [Fact]
    public async Task GetOrderById_ExceedingRateLimit_Returns429TooManyRequests()
    {
        for (var i = 0; i < OrderRateLimiting.PermitLimit; i++)
        {
            var response = await _client.GetAsync($"/api/orders/{Guid.NewGuid()}");
            Assert.NotEqual((HttpStatusCode)429, response.StatusCode);
        }

        var limited = await _client.GetAsync($"/api/orders/{Guid.NewGuid()}");

        Assert.Equal((HttpStatusCode)429, limited.StatusCode);
    }
}