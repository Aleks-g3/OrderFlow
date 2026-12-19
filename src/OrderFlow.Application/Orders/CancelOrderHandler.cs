using Microsoft.Extensions.Logging;
using OrderFlow.Application.Abstractions;
using OrderFlow.Domain.Abstractions;
using OrderFlow.Domain.ValueObjects;

namespace OrderFlow.Application.Orders;

public abstract record CancelOrderOutcome
{
    public sealed record Succeeded(byte[] UpdatedRowVersion) : CancelOrderOutcome;
    public sealed record NotFound : CancelOrderOutcome;
    public sealed record PreconditionFailed(byte[] CurrentRowVersion) : CancelOrderOutcome;
    public sealed record InvalidTransition(string Message) : CancelOrderOutcome;
    public sealed record ValidationFailed(string Message) : CancelOrderOutcome;
}

public sealed class CancelOrderHandler
{
    private readonly IOrdersUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<CancelOrderHandler> _logger;

    public CancelOrderHandler(
        IOrdersUnitOfWork unitOfWork,
        TimeProvider timeProvider,
        ILogger<CancelOrderHandler> logger)
    {
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<CancelOrderOutcome> HandleAsync(
        Guid orderId,
        string? reason,
        byte[] expectedRowVersion,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return new CancelOrderOutcome.ValidationFailed("Cancellation reason is required.");

        if (orderId == Guid.Empty)
            return new CancelOrderOutcome.NotFound();

        var id = OrderId.From(orderId);
        var order = await _unitOfWork.FindAsync(id, cancellationToken);

        if (order is null)
            return new CancelOrderOutcome.NotFound();

        if (!order.RowVersion.AsSpan().SequenceEqual(expectedRowVersion))
            return new CancelOrderOutcome.PreconditionFailed(order.RowVersion);

        _unitOfWork.SetOriginalRowVersion(order, expectedRowVersion);

        try
        {
            order.Cancel(reason, _timeProvider.GetUtcNow().UtcDateTime);
        }
        catch (DomainRuleViolationException ex)
        {
            _logger.LogWarning("Order {OrderId} cancellation rejected: {Reason}", orderId, ex.Message);
            return new CancelOrderOutcome.InvalidTransition(ex.Message);
        }

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Order {OrderId} cancelled.", orderId);
            return new CancelOrderOutcome.Succeeded(order.RowVersion);
        }
        catch (ConcurrencyConflictException)
        {
            _logger.LogWarning("Concurrency conflict while cancelling order {OrderId}.", orderId);
            var fresh = await _unitOfWork.FindReadOnlyAsync(id, cancellationToken);

            return new CancelOrderOutcome.PreconditionFailed(fresh?.RowVersion ?? []);
        }
    }
}