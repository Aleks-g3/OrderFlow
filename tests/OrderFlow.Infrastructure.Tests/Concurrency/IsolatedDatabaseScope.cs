using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using OrderFlow.Application.Events;
using OrderFlow.Infrastructure.Messaging;
using OrderFlow.Infrastructure.Persistence;
using Xunit;

namespace OrderFlow.Infrastructure.Tests.Concurrency;

public sealed class IsolatedDatabaseScope : IAsyncLifetime
{
    private readonly string _masterConnectionString;

    public string DatabaseName { get; } = $"OrderFlow_Test_{Guid.NewGuid():N}";
    public string ConnectionString { get; }

    public IsolatedDatabaseScope(string masterConnectionString)
    {
        if (!DatabaseName.All(c => char.IsLetterOrDigit(c) || c == '_'))
            throw new InvalidOperationException("Test database name contains unsupported characters.");

        _masterConnectionString = masterConnectionString;
        var builder = new SqlConnectionStringBuilder(masterConnectionString) { InitialCatalog = DatabaseName };
        ConnectionString = builder.ConnectionString;
    }

    public async Task InitializeAsync()
    {
        await using var ctx = CreateContext();
        await ctx.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        SqlConnection.ClearAllPools();
        await using var conn = new SqlConnection(_masterConnectionString);
        await conn.OpenAsync();

        var escapedDatabaseName = DatabaseName.Replace("]", "]]");
        var dropSql = $"""
            IF DB_ID(N'{escapedDatabaseName}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{escapedDatabaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{escapedDatabaseName}];
            END
            """;

        await using var cmd = new SqlCommand(dropSql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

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