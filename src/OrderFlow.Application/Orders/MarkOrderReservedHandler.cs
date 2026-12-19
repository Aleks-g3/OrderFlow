using Microsoft.Extensions.Logging;
using OrderFlow.Application.Abstractions;
using OrderFlow.Domain.ValueObjects;

namespace OrderFlow.Application.Orders;

public sealed class MarkOrderReservedHandler
{
    private readonly IOrdersUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<MarkOrderReservedHandler> _logger;

    public MarkOrderReservedHandler(
        IOrdersUnitOfWork unitOfWork,
        TimeProvider timeProvider,
        ILogger<MarkOrderReservedHandler> logger)
    {
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task HandleAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        const int maxRetries = 3;
        var id = OrderId.From(orderId);

        for (var attempt = 1; attempt <= maxRetries; attempt++)
        {
            var order = await _unitOfWork.FindAsync(id, cancellationToken)
                ?? throw new KeyNotFoundException($"Order {orderId} not found.");

            order.MarkReserved(_timeProvider.GetUtcNow().UtcDateTime);

            try
            {
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                _logger.LogInformation("Order {OrderId} marked as reserved.", orderId);
                return;
            }
            catch (ConcurrencyConflictException) when (attempt < maxRetries)
            {
                _logger.LogWarning(
                    "Concurrency conflict while marking order {OrderId} as reserved; retrying ({Attempt}/{MaxRetries}).",
                    orderId,
                    attempt,
                    maxRetries);
                _unitOfWork.ClearChangeTracker();
            }
        }

        throw new ConcurrencyConflictException(
            $"Could not mark order {orderId} as reserved after {maxRetries} concurrency retries.");
    }
}