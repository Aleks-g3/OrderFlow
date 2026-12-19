using OrderFlow.Domain.Abstractions;
using OrderFlow.Domain.ValueObjects;

namespace OrderFlow.Domain.Aggregates;

public enum OrderStatus
{
    Draft = 0,
    Submitted = 1,
    Reserved = 2,
    Cancelled = 3
}

public sealed record OrderItem
{
    public Guid ProductId { get; init; }
    public int Quantity { get; init; }
    public Money UnitPrice { get; init; } = default!;
    public Money LineTotal => UnitPrice * Quantity;
}

public sealed record OrderSubmittedDomainEvent(
    Guid OrderId,
    string CustomerEmail,
    decimal TotalAmount,
    string Currency,
    string Region,
    DateTime OccurredAtUtc
) : IDomainEvent;

public sealed record OrderReservedDomainEvent(
    Guid OrderId,
    string Region,
    DateTime OccurredAtUtc
) : IDomainEvent;

public sealed record OrderCancelledDomainEvent(
    Guid OrderId,
    string Region,
    string Reason,
    DateTime OccurredAtUtc
) : IDomainEvent;

public sealed class Order : AggregateRoot<OrderId>
{
    private readonly List<OrderItem> _items = [];

    private Order() { }

    public Email CustomerEmail { get; private set; } = default!;
    public string Currency { get; private set; } = default!;
    public string Region { get; private set; } = default!;
    public OrderStatus Status { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<OrderItem> Items => _items.AsReadOnly();

    public Money TotalAmount =>
        _items.Aggregate(new Money(0m, Currency), (total, item) => total + item.LineTotal);

    public static Order CreateDraft(Email customerEmail, string currency, string region)
    {
        ArgumentNullException.ThrowIfNull(customerEmail);

        return new Order
        {
            Id = OrderId.New(),
            CustomerEmail = customerEmail,
            Currency = Money.NormalizeCurrency(currency),
            Region = NormalizeRegion(region),
            Status = OrderStatus.Draft
        };
    }

    public void AddItem(Guid productId, int quantity, Money unitPrice)
    {
        if (Status != OrderStatus.Draft)
            throw new DomainRuleViolationException("Items can only be added to a draft order.");
        if (productId == Guid.Empty)
            throw new ArgumentException("ProductId is required.", nameof(productId));
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be positive.");
        if (unitPrice is null)
            throw new ArgumentNullException(nameof(unitPrice));
        if (!string.Equals(unitPrice.Currency, Currency, StringComparison.Ordinal))
            throw new ArgumentException("Item currency must match the order currency.", nameof(unitPrice));

        var lineTotal = unitPrice * quantity;
        var projectedTotal = _items.Sum(item => item.LineTotal.Amount) + lineTotal.Amount;
        if (projectedTotal > Money.MaxAmount)
            throw new ArgumentException("Order total exceeds supported range.", nameof(unitPrice));

        _items.Add(new OrderItem
        {
            ProductId = productId,
            Quantity = quantity,
            UnitPrice = unitPrice
        });
    }

    private static string NormalizeRegion(string? region)
    {
        if (string.IsNullOrWhiteSpace(region))
            throw new ArgumentException("Region is required.", nameof(region));

        var normalized = region.Trim().ToUpperInvariant();
        if (normalized.Length > 16)
            throw new ArgumentException("Region must not exceed 16 characters.", nameof(region));

        return normalized;
    }

    public void Submit(Func<Order, bool> acceptanceRule, DateTime utcNow)
    {
        if (Status != OrderStatus.Draft)
            throw new DomainRuleViolationException(
                $"Only draft orders can be submitted. Current: {Status}.");

        ArgumentNullException.ThrowIfNull(acceptanceRule);

        if (!acceptanceRule(this))
            throw new DomainRuleViolationException("Order failed business acceptance policy.");

        Status = OrderStatus.Submitted;

        RaiseDomainEvent(new OrderSubmittedDomainEvent(
            OrderId: Id.Value,
            CustomerEmail: CustomerEmail.Value,
            TotalAmount: TotalAmount.Amount,
            Currency: Currency,
            Region: Region,
            OccurredAtUtc: utcNow));
    }

    public void MarkReserved(DateTime utcNow)
    {
        if (Status == OrderStatus.Reserved)
            return;

        if (Status != OrderStatus.Submitted)
            throw new DomainRuleViolationException(
                $"Only submitted orders can be marked as reserved. Current: {Status}.");

        Status = OrderStatus.Reserved;

        RaiseDomainEvent(new OrderReservedDomainEvent(
            OrderId: Id.Value,
            Region: Region,
            OccurredAtUtc: utcNow));
    }

    public void Cancel(string reason, DateTime utcNow)
    {
        if (Status == OrderStatus.Cancelled)
            return;

        if (Status == OrderStatus.Draft)
            throw new DomainRuleViolationException("Draft orders cannot be cancelled; discard them instead.");

        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Cancellation reason is required.", nameof(reason));

        Status = OrderStatus.Cancelled;

        RaiseDomainEvent(new OrderCancelledDomainEvent(
            OrderId: Id.Value,
            Region: Region,
            Reason: reason.Trim(),
            OccurredAtUtc: utcNow));
    }
}