using Microsoft.EntityFrameworkCore;
using OrderFlow.Application.Events;
using OrderFlow.Infrastructure.Messaging;
using OrderFlow.Infrastructure.Persistence;
using Testcontainers.MsSql;
using Xunit;

namespace OrderFlow.Infrastructure.Tests.Concurrency;

public sealed class SqlServerFixture : IAsyncLifetime
{
    private const string SqlServerImage =
        "mcr.microsoft.com/mssql/server@sha256:4525e3efac9f3e241cb003bb2ff2a82818b502f37e12049d788b1a9fa7e13b7f";

    private readonly MsSqlContainer _container = new MsSqlBuilder()
        .WithImage(SqlServerImage)
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await using var ctx = CreateContext();
        await ctx.Database.EnsureCreatedAsync();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    public OrdersDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<OrdersDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;

        IIntegrationEventMapper[] mappers =
        [
            new OrderSubmittedEventMapper(),
            new OrderReservedEventMapper(),
            new OrderCancelledEventMapper()
        ];

        return new OrdersDbContext(options, mappers);
    }
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SqlServerCollection";
}