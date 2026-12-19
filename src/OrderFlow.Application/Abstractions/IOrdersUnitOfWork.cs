using OrderFlow.Domain.Aggregates;
using OrderFlow.Domain.ValueObjects;

namespace OrderFlow.Application.Abstractions;

public sealed class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException(string message, Exception? innerException = null)
        : base(message, innerException) { }
}

public interface IOrdersUnitOfWork
{
    void Add(Order order);
    Task<Order?> FindAsync(OrderId orderId, CancellationToken cancellationToken = default);
    Task<Order?> FindReadOnlyAsync(OrderId orderId, CancellationToken cancellationToken = default);
    void SetOriginalRowVersion(Order order, byte[] rowVersion);
    void ClearChangeTracker();
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}