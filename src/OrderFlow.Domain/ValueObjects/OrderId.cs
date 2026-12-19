namespace OrderFlow.Domain.ValueObjects;

public readonly record struct OrderId(Guid Value)
{
    public static OrderId New() => new(Guid.NewGuid());
    public static OrderId From(Guid value) =>
        value == Guid.Empty
            ? throw new ArgumentException("OrderId cannot be empty.", nameof(value))
            : new(value);
}