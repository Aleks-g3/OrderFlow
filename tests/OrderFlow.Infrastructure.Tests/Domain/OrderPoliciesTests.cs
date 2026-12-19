using OrderFlow.Domain.Aggregates;
using OrderFlow.Domain.Policies;
using OrderFlow.Domain.ValueObjects;
using Xunit;

namespace OrderFlow.Infrastructure.Tests.Domain;

public sealed class OrderPoliciesTests
{
    private static Order CreateOrderWithItem(string region, string currency, decimal amount)
    {
        var order = Order.CreateDraft(new Email("klient@firma.pl"), currency, region);
        order.AddItem(Guid.NewGuid(), quantity: 1, new Money(amount, currency));
        return order;
    }

    [Fact]
    public void NonEmptyOrder_EvaluatesItemsCount()
    {
        var empty = Order.CreateDraft(new Email("klient@firma.pl"), "EUR", "EU");
        var nonEmpty = CreateOrderWithItem("EU", "EUR", 50m);

        Assert.False(OrderPolicies.NonEmptyOrder(empty));
        Assert.True(OrderPolicies.NonEmptyOrder(nonEmpty));
    }

    [Theory]
    [InlineData("US", "USD", 25_000.00, true)]
    [InlineData("US", "USD", 25_000.01, false)]
    [InlineData("EU", "EUR", 100_000.00, true)]
    public void UsOrderValueLimit_EvaluatesRegionAndAmount(string region, string currency, double amount, bool expected)
    {
        var order = CreateOrderWithItem(region, currency, (decimal)amount);
        Assert.Equal(expected, OrderPolicies.UsOrderValueLimit(order));
    }

    [Fact]
    public void CombineAll_RequiresEveryRuleToPass()
    {
        var combined = OrderPolicies.CombineAll(OrderPolicies.NonEmptyOrder, OrderPolicies.UsOrderValueLimit);

        Assert.True(combined(CreateOrderWithItem("US", "USD", 10_000m)));
        Assert.False(combined(CreateOrderWithItem("US", "USD", 30_000m)));
        Assert.False(combined(Order.CreateDraft(new Email("klient@firma.pl"), "EUR", "EU")));
    }
}