using System.Net;
using OrderFlow.Infrastructure.Tests.Concurrency;
using Xunit;

namespace OrderFlow.Api.IntegrationTests;

[Collection(SqlServerCollection.Name)]
public sealed class HealthEndpointTests : IAsyncLifetime
{
    private readonly IsolatedDatabaseScope _dbScope;
    private readonly OrderFlowApiFactory _factory;
    private readonly HttpClient _client;

    public HealthEndpointTests(SqlServerFixture sqlFixture)
    {
        _dbScope = new IsolatedDatabaseScope(sqlFixture.ConnectionString);
        _factory = new OrderFlowApiFactory(() => _dbScope.ConnectionString);
        _client = _factory.CreateClient();
    }

    public Task InitializeAsync() => _dbScope.InitializeAsync();

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        await _dbScope.DisposeAsync();
    }

    [Fact]
    public async Task GetHealth_WhenDatabaseIsAvailable_Returns200Healthy()
    {
        var response = await _client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }
}
