using Microsoft.Extensions.Logging;
using MMCA.Common.Application.Interfaces.Events;
using MMCA.Common.Domain.Enums;
using Contoso.Support.Orders.Domain.Orders.DomainEvents;

namespace Contoso.Support.Orders.Application.Orders.DomainEventHandlers;

/// <summary>
/// In-process consumer of the <see cref="OrderChanged"/> domain event: writes an audit log line on
/// every order mutation (Updated / Deleted). Demonstrates the intra-module domain-event path: raised
/// via <c>AddDomainEvent</c> on the aggregate and dispatched by the <c>DomainEventDispatcher</c> after
/// <c>SaveChangesAsync</c>, within the same transaction. Auto-discovered by the module scan.
/// Creation is audited separately by the integration-event consumer (<c>OrderOpenedHandler</c>),
/// because the aggregate omits the Added domain event (DB-generated id).
/// </summary>
public sealed partial class OrderChangedAuditHandler(ILogger<OrderChangedAuditHandler> logger)
    : IDomainEventHandler<OrderChanged>
{
    public Task HandleAsync(OrderChanged domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        LogOrderChanged(logger, domainEvent.OrderId, domainEvent.State);

        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Audit: order {OrderId} {State}.")]
    private static partial void LogOrderChanged(ILogger logger, int orderId, DomainEntityState state);
}
