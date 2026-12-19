namespace OrderFlow.Contracts.Events;

public sealed record OrderSubmittedIntegrationEvent(
    Guid OrderId,
    string CustomerEmail,
    decimal TotalAmount,
    string Currency,
    string Region,
    DateTime OccurredAtUtc
);

public sealed record OrderReservedIntegrationEvent(
    Guid OrderId,
    DateTime ReservedAtUtc
);

public sealed record OrderCancelledIntegrationEvent(
    Guid OrderId,
    string Region,
    string Reason,
    DateTime CancelledAtUtc
);