namespace Contoso.Support.Orders.Shared.Orders;

/// <summary>
/// Lifecycle status of a support order.
/// </summary>
public enum OrderStatus
{
    Open = 0,
    InProgress = 1,
    Resolved = 2,
    Closed = 3,
}
