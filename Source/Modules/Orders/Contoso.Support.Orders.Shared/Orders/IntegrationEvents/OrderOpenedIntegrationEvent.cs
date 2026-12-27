using MMCA.Common.Domain.Attributes;
using MMCA.Common.Domain.DomainEvents;

namespace Contoso.Support.Orders.Shared.Orders.IntegrationEvents;

/// <summary>
/// Raised when a order is opened. Lives in the Shared layer so other modules (or extracted
/// services) can consume it without referencing Orders.Domain. Carries the framework
/// <see cref="BaseIntegrationEvent.SchemaVersion"/> (default 1, ADR-010): a breaking change uses a
/// new event type plus an upcaster, never a silent reshape of this contract.
/// </summary>
/// <param name="OrderId">The newly opened order's database-generated identifier.</param>
/// <param name="RequesterUserId">The user who opened the order.</param>
[EventName("Orders.OrderOpened.v1")]
public sealed record class OrderOpenedIntegrationEvent(OrderIdentifierType OrderId, int RequesterUserId)
    : BaseIntegrationEvent;
