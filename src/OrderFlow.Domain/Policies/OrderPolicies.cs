using OrderFlow.Domain.Aggregates;

namespace OrderFlow.Domain.Policies;

public static class OrderPolicies
{
    public const decimal UsOrderValueLimitAmount = 25_000m;

    public static bool NonEmptyOrder(Order order) => order.Items.Count > 0;

    public static bool UsOrderValueLimit(Order order) =>
        order.Region != "US" || order.TotalAmount.Amount <= UsOrderValueLimitAmount;

    public static Func<Order, bool> CombineAll(params Func<Order, bool>[] rules) =>
        order => rules.All(rule => rule(order));
}