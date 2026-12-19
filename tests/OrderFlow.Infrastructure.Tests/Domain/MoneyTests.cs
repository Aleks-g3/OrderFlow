using OrderFlow.Domain.ValueObjects;
using Xunit;

namespace OrderFlow.Infrastructure.Tests.Domain;

public sealed class MoneyTests
{
    [Fact]
    public void Constructor_ValidAmount_NormalizesCurrencyAndRoundsAmount()
    {
        var money = new Money(10.555m, "eur");

        Assert.Equal("EUR", money.Currency);
        Assert.Equal(10.56m, money.Amount);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(-100)]
    public void Constructor_NegativeAmount_ThrowsArgumentOutOfRangeException(decimal amount) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new Money(amount, "EUR"));

    [Fact]
    public void Constructor_AmountAboveMax_ThrowsArgumentOutOfRangeException() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new Money(Money.MaxAmount + 0.01m, "EUR"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("EU")]
    [InlineData("EURO")]
    [InlineData("E1R")]
    public void Constructor_InvalidCurrency_ThrowsArgumentException(string? currency) =>
        Assert.Throws<ArgumentException>(() => new Money(10m, currency!));

    [Fact]
    public void Multiply_WhenQuantityIsNotPositive_ThrowsArgumentOutOfRangeException()
    {
        var money = new Money(10m, "EUR");

        Assert.Throws<ArgumentOutOfRangeException>(() => money * 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => money * -1);
    }

    [Fact]
    public void Multiply_WhenLineTotalExceedsSupportedRange_ThrowsArgumentOutOfRangeException()
    {
        var money = new Money(Money.MaxAmount, "EUR");

        Assert.Throws<ArgumentOutOfRangeException>(() => money * 2);
        Assert.Throws<ArgumentOutOfRangeException>(() => money * int.MaxValue);
    }

    [Fact]
    public void Add_SameCurrency_SumsAmounts()
    {
        var sum = new Money(10.25m, "EUR") + new Money(5.10m, "EUR");

        Assert.Equal(15.35m, sum.Amount);
        Assert.Equal("EUR", sum.Currency);
    }

    [Fact]
    public void Add_DifferentCurrencies_ThrowsArgumentException() =>
        Assert.Throws<ArgumentException>(() =>
            _ = new Money(10m, "EUR") + new Money(10m, "USD"));
}
