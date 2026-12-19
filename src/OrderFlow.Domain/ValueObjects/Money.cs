namespace OrderFlow.Domain.ValueObjects;

public sealed record Money
{
    public const decimal MaxAmount = 9_999_999_999_999_999.99m;

    public decimal Amount { get; }
    public string Currency { get; }

    public Money(decimal amount, string currency)
    {
        if (amount < 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount cannot be negative.");

        var rounded = Math.Round(amount, 2, MidpointRounding.ToEven);
        if (rounded > MaxAmount)
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount exceeds supported range.");

        Currency = NormalizeCurrency(currency);
        Amount = rounded;
    }

    public static Money operator *(Money money, int quantity)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be positive.");

        return new(money.Amount * quantity, money.Currency);
    }

    public static Money operator +(Money left, Money right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        if (!string.Equals(left.Currency, right.Currency, StringComparison.Ordinal))
            throw new ArgumentException("Currencies must match.", nameof(right));

        return new(left.Amount + right.Amount, left.Currency);
    }

    internal static string NormalizeCurrency(string? currency)
    {
        if (string.IsNullOrWhiteSpace(currency))
            throw new ArgumentException("Currency is required.", nameof(currency));

        var normalized = currency.Trim().ToUpperInvariant();
        if (normalized.Length != 3 || !normalized.All(c => c >= 'A' && c <= 'Z'))
            throw new ArgumentException("Currency must be a 3-letter code.", nameof(currency));

        return normalized;
    }
}