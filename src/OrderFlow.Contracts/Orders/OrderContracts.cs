namespace OrderFlow.Contracts.Orders;

public sealed record CreateOrderItemDto(Guid ProductId, int Quantity, decimal UnitPrice);

public sealed record CreateOrderRequest(
    string CustomerEmail,
    string Currency,
    string Region,
    IReadOnlyList<CreateOrderItemDto> Items
);

public sealed record CancelOrderRequest(string Reason);

public sealed record OrderAcceptedResponse(Guid OrderId, string Status);

public sealed record OrderStatusResponse(
    Guid OrderId,
    string CustomerEmail,
    string Status,
    decimal TotalAmount,
    string Currency,
    string Region
);