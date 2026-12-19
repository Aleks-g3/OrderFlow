using OrderFlow.Application.Abstractions;
using OrderFlow.Contracts.Orders;
using OrderFlow.Domain.ValueObjects;

namespace OrderFlow.Application.Orders;

public sealed record OrderWithVersionResult(
    OrderStatusResponse Order,
    byte[] RowVersion
);

public sealed class GetOrderByIdQueryHandler
{
    private readonly IOrdersUnitOfWork _unitOfWork;

    public GetOrderByIdQueryHandler(IOrdersUnitOfWork unitOfWork) => _unitOfWork = unitOfWork;

    public async Task<OrderWithVersionResult?> HandleAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        if (orderId == Guid.Empty) return null;

        var order = await _unitOfWork.FindReadOnlyAsync(OrderId.From(orderId), cancellationToken);
        if (order is null) return null;

        var dto = new OrderStatusResponse(
            order.Id.Value,
            order.CustomerEmail.Value,
            order.Status.ToString(),
            order.TotalAmount.Amount,
            order.TotalAmount.Currency,
            order.Region);

        return new OrderWithVersionResult(dto, order.RowVersion);
    }
}