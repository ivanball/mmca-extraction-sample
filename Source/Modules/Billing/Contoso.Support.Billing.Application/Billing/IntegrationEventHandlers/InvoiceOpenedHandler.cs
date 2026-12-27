using Microsoft.Extensions.Logging;
using MMCA.Common.Application.Interfaces.Events;
using Contoso.Support.Billing.Shared.Billing.IntegrationEvents;

namespace Contoso.Support.Billing.Application.Billing.IntegrationEventHandlers;

/// <summary>
/// Consumes <see cref="InvoiceOpenedIntegrationEvent"/>. In this monolith seed it just logs; in a real
/// system this is where a notification/email/analytics side effect would live. The same handler runs
/// in-process now and over the broker once the Billing module is extracted (ADR-003 / ADR-008).
/// Auto-discovered by the module scan (singleton lifetime); the dispatcher routes the outbox-published event here.
/// </summary>
public sealed partial class InvoiceOpenedHandler(ILogger<InvoiceOpenedHandler> logger)
    : IIntegrationEventHandler<InvoiceOpenedIntegrationEvent>
{
    public Task HandleAsync(InvoiceOpenedIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        LogInvoiceOpened(logger, integrationEvent.InvoiceId, integrationEvent.RequesterUserId, integrationEvent.SchemaVersion);

        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Integration event: invoice {InvoiceId} opened by user {RequesterUserId} (schema v{SchemaVersion}).")]
    private static partial void LogInvoiceOpened(ILogger logger, int invoiceId, int requesterUserId, int schemaVersion);
}
