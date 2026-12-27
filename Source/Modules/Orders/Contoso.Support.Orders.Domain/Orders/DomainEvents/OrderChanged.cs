using MMCA.Common.Domain.DomainEvents;
using MMCA.Common.Domain.Enums;

namespace Contoso.Support.Orders.Domain.Orders.DomainEvents;

/// <summary>
/// Domain event raised when a <c>Order</c> is opened, mutated, or deleted. Captured into the
/// outbox by <c>ApplicationDbContext.SaveChangesAsync</c> and dispatched after commit.
/// </summary>
/// <param name="State">The lifecycle state change (Added, Updated, or Deleted).</param>
/// <param name="OrderId">The affected order's identifier.</param>
public sealed record class OrderChanged(
    DomainEntityState State,
    OrderIdentifierType OrderId)
    : EntityChangedEvent<OrderIdentifierType>(State, OrderId);
