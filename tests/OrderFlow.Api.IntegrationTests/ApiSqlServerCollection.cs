using OrderFlow.Infrastructure.Tests.Concurrency;
using Xunit;

namespace OrderFlow.Api.IntegrationTests;

[CollectionDefinition(SqlServerCollection.Name)]
public sealed class ApiSqlServerCollection : ICollectionFixture<SqlServerFixture>
{
}