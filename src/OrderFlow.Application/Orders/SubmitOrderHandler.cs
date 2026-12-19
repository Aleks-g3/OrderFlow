using Microsoft.Extensions.Logging;
using OrderFlow.Application.Abstractions;
using OrderFlow.Contracts.Orders;
using OrderFlow.Domain.Aggregates;
using OrderFlow.Domain.Policies;
using OrderFlow.Domain.ValueObjects;

namespace OrderFlow.Application.Orders;

public sealed class SubmitOrderHandler
{
    private static readonly Func<Order, bool> AcceptanceRule =
        OrderPolicies.CombineAll(OrderPolicies.NonEmptyOrder, OrderPolicies.UsOrderValueLimit);

    private readonly IOrdersUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SubmitOrderHandler> _logger;

    public SubmitOrderHandler(
        IOrdersUnitOfWork unitOfWork,
        TimeProvider timeProvider,
        ILogger<SubmitOrderHandler> logger)
    {
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<OrderAcceptedResponse> HandleAsync(
        CreateOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Items is null || request.Items.Count == 0)
            throw new ArgumentException("Order must contain at least one item.", nameof(request.Items));

        var email = new Email(request.CustomerEmail);
        var order = Order.CreateDraft(email, request.Currency, request.Region);

        foreach (var item in request.Items)
        {
            if (item is null)
                throw new ArgumentException("Order item cannot be null.", nameof(request.Items));

            order.AddItem(item.ProductId, item.Quantity, new Money(item.UnitPrice, request.Currency));
        }

        order.Submit(AcceptanceRule, _timeProvider.GetUtcNow().UtcDateTime);
        _unitOfWork.Add(order);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Order {OrderId} submitted for region {Region} with total {TotalAmount} {Currency}",
            order.Id.Value,
            order.Region,
            order.TotalAmount.Amount,
            order.TotalAmount.Currency);

        return new OrderAcceptedResponse(order.Id.Value, order.Status.ToString());
    }
}