using Microsoft.Extensions.Logging;
using MMCA.Common.Application.Interfaces.Events;
using MMCA.Common.Domain.Enums;
using Contoso.Support.Billing.Domain.Billing.DomainEvents;

namespace Contoso.Support.Billing.Application.Billing.DomainEventHandlers;

/// <summary>
/// In-process consumer of the <see cref="InvoiceChanged"/> domain event: writes an audit log line on
/// every invoice mutation (Updated / Deleted). Demonstrates the intra-module domain-event path: raised
/// via <c>AddDomainEvent</c> on the aggregate and dispatched by the <c>DomainEventDispatcher</c> after
/// <c>SaveChangesAsync</c>, within the same transaction. Auto-discovered by the module scan.
/// Creation is audited separately by the integration-event consumer (<c>InvoiceOpenedHandler</c>),
/// because the aggregate omits the Added domain event (DB-generated id).
/// </summary>
public sealed partial class InvoiceChangedAuditHandler(ILogger<InvoiceChangedAuditHandler> logger)
    : IDomainEventHandler<InvoiceChanged>
{
    public Task HandleAsync(InvoiceChanged domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        LogInvoiceChanged(logger, domainEvent.InvoiceId, domainEvent.State);

        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Audit: invoice {InvoiceId} {State}.")]
    private static partial void LogInvoiceChanged(ILogger logger, int invoiceId, DomainEntityState state);
}
