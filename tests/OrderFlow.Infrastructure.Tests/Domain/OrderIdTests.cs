using OrderFlow.Domain.ValueObjects;
using Xunit;

namespace OrderFlow.Infrastructure.Tests.Domain;

public sealed class OrderIdTests
{
    [Fact]
    public void From_EmptyGuid_ThrowsArgumentException() =>
        Assert.Throws<ArgumentException>(() => OrderId.From(Guid.Empty));

    [Fact]
    public void New_CreatesNonEmptyId() =>
        Assert.NotEqual(Guid.Empty, OrderId.New().Value);

    [Fact]
    public void From_ValidGuid_PreservesValue()
    {
        var guid = Guid.NewGuid();
        Assert.Equal(guid, OrderId.From(guid).Value);
    }
}
