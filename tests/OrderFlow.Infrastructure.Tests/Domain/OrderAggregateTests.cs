using OrderFlow.Domain.Abstractions;
using OrderFlow.Domain.Aggregates;
using OrderFlow.Domain.Policies;
using OrderFlow.Domain.ValueObjects;
using Xunit;

namespace OrderFlow.Infrastructure.Tests.Domain;

public sealed class OrderAggregateTests
{
    private static Order CreateSubmittedOrder(string region = "EU")
    {
        var order = Order.CreateDraft(new Email("Klient@Firma.PL"), "EUR", region);
        order.AddItem(Guid.NewGuid(), 2, new Money(100m, "EUR"));
        order.Submit(OrderPolicies.CombineAll(OrderPolicies.NonEmptyOrder, OrderPolicies.UsOrderValueLimit),
            new DateTime(2026, 12, 19, 0, 0, 0, DateTimeKind.Utc));
        order.ClearDomainEvents();
        return order;
    }

    [Fact]
    public void Submit_ValidOrder_ChangesStatusAndRaisesEvent()
    {
        var utcNow = new DateTime(2026, 12, 19, 1, 0, 0, DateTimeKind.Utc);
        var order = Order.CreateDraft(new Email("Klient@Firma.PL"), "eur", "eu");
        order.AddItem(Guid.NewGuid(), 2, new Money(75.25m, "EUR"));

        order.Submit(OrderPolicies.NonEmptyOrder, utcNow);

        Assert.Equal(OrderStatus.Submitted, order.Status);
        var submitted = Assert.IsType<OrderSubmittedDomainEvent>(Assert.Single(order.DomainEvents));
        Assert.Equal(150.50m, submitted.TotalAmount);
        Assert.Equal("EU", submitted.Region);
    }

    [Theory]
    [InlineData(OrderStatus.Submitted)]
    [InlineData(OrderStatus.Reserved)]
    [InlineData(OrderStatus.Cancelled)]
    public void Submit_WhenOrderIsNotDraft_ThrowsDomainRuleViolationException(OrderStatus status)
    {
        var order = CreateSubmittedOrder();
        switch (status)
        {
            case OrderStatus.Reserved:
                order.MarkReserved(new DateTime(2026, 12, 19, 1, 5, 0, DateTimeKind.Utc));
                break;
            case OrderStatus.Cancelled:
                order.Cancel("Anulowane", new DateTime(2026, 12, 19, 1, 5, 0, DateTimeKind.Utc));
                break;
        }
        order.ClearDomainEvents();

        Assert.Throws<DomainRuleViolationException>(() =>
            order.Submit(OrderPolicies.NonEmptyOrder, new DateTime(2026, 12, 19, 1, 10, 0, DateTimeKind.Utc)));

        Assert.Equal(status, order.Status);
        Assert.Empty(order.DomainEvents);
    }

    [Fact]
    public void Submit_WhenAcceptancePolicyFails_ThrowsDomainRuleViolationException()
    {
        var order = Order.CreateDraft(new Email("klient@firma.pl"), "EUR", "EU");
        order.AddItem(Guid.NewGuid(), 1, new Money(10m, "EUR"));

        Assert.Throws<DomainRuleViolationException>(() =>
            order.Submit(_ => false, new DateTime(2026, 12, 19, 1, 10, 0, DateTimeKind.Utc)));

        Assert.Equal(OrderStatus.Draft, order.Status);
        Assert.Empty(order.DomainEvents);
    }

    [Fact]
    public void Submit_NullAcceptanceRule_ThrowsArgumentNullException()
    {
        var order = Order.CreateDraft(new Email("klient@firma.pl"), "EUR", "EU");
        order.AddItem(Guid.NewGuid(), 1, new Money(10m, "EUR"));

        Assert.Throws<ArgumentNullException>(() => order.Submit(null!, DateTime.UtcNow));

        Assert.Equal(OrderStatus.Draft, order.Status);
        Assert.Empty(order.DomainEvents);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("EURO")]
    [InlineData("E1R")]
    public void CreateDraft_InvalidCurrency_ThrowsArgumentException(string? currency) =>
        Assert.Throws<ArgumentException>(() =>
            Order.CreateDraft(new Email("klient@firma.pl"), currency!, "EU"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("12345678901234567")]
    public void CreateDraft_InvalidRegion_ThrowsArgumentException(string? region) =>
        Assert.Throws<ArgumentException>(() =>
            Order.CreateDraft(new Email("klient@firma.pl"), "EUR", region!));

    [Fact]
    public void AddItem_EmptyProductId_ThrowsArgumentException()
    {
        var order = Order.CreateDraft(new Email("klient@firma.pl"), "EUR", "EU");

        Assert.Throws<ArgumentException>(() =>
            order.AddItem(Guid.Empty, 1, new Money(10m, "EUR")));
    }

    [Fact]
    public void AddItem_CurrencyMismatch_ThrowsArgumentException()
    {
        var order = Order.CreateDraft(new Email("klient@firma.pl"), "EUR", "EU");

        Assert.Throws<ArgumentException>(() =>
            order.AddItem(Guid.NewGuid(), 1, new Money(10m, "USD")));
    }

    [Fact]
    public void AddItem_QuantityNotPositive_ThrowsArgumentOutOfRangeException()
    {
        var order = Order.CreateDraft(new Email("klient@firma.pl"), "EUR", "EU");

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            order.AddItem(Guid.NewGuid(), 0, new Money(10m, "EUR")));
    }

    [Fact]
    public void AddItem_WhenLineTotalExceedsSupportedRange_ThrowsArgumentOutOfRangeException()
    {
        var order = Order.CreateDraft(new Email("klient@firma.pl"), "EUR", "EU");

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            order.AddItem(Guid.NewGuid(), 2, new Money(Money.MaxAmount, "EUR")));
    }

    [Fact]
    public void AddItem_WhenCumulativeTotalExceedsSupportedRange_ThrowsArgumentException()
    {
        var order = Order.CreateDraft(new Email("klient@firma.pl"), "EUR", "EU");
        order.AddItem(Guid.NewGuid(), 1, new Money(6_000_000_000_000_000m, "EUR"));

        Assert.Throws<ArgumentException>(() =>
            order.AddItem(Guid.NewGuid(), 1, new Money(6_000_000_000_000_000m, "EUR")));
    }

    [Fact]
    public void MarkReserved_FromSubmitted_IsIdempotentOnSecondCall()
    {
        var order = CreateSubmittedOrder();
        var t1 = new DateTime(2026, 12, 19, 1, 15, 0, DateTimeKind.Utc);

        order.MarkReserved(t1);
        Assert.Equal(OrderStatus.Reserved, order.Status);
        Assert.Single(order.DomainEvents);

        order.ClearDomainEvents();
        order.MarkReserved(t1.AddMinutes(5));
        Assert.Empty(order.DomainEvents);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cancel_FromSubmittedOrReserved_SetsCancelledAndRaisesEvent(bool markReservedFirst)
    {
        var order = CreateSubmittedOrder();
        if (markReservedFirst)
        {
            order.MarkReserved(new DateTime(2026, 12, 19, 1, 5, 0, DateTimeKind.Utc));
            order.ClearDomainEvents();
        }

        order.Cancel("Brak towaru", new DateTime(2026, 12, 19, 1, 10, 0, DateTimeKind.Utc));

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        var cancelled = Assert.IsType<OrderCancelledDomainEvent>(Assert.Single(order.DomainEvents));
        Assert.Equal("Brak towaru", cancelled.Reason);
    }

    [Fact]
    public void Cancel_FromDraft_ThrowsDomainRuleViolationException()
    {
        var order = Order.CreateDraft(new Email("klient@firma.pl"), "EUR", "EU");
        Assert.Throws<DomainRuleViolationException>(() => order.Cancel("Draft", DateTime.UtcNow));
    }
}