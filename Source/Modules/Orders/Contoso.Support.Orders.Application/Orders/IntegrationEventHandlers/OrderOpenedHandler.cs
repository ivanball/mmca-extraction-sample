using Microsoft.Extensions.Logging;
using MMCA.Common.Application.Interfaces.Events;
using Contoso.Support.Orders.Shared.Orders.IntegrationEvents;

namespace Contoso.Support.Orders.Application.Orders.IntegrationEventHandlers;

/// <summary>
/// Consumes <see cref="OrderOpenedIntegrationEvent"/>. In this monolith seed it just logs; in a real
/// system this is where a notification/email/analytics side effect would live. The same handler runs
/// in-process now and over the broker once the Orders module is extracted (ADR-003 / ADR-008).
/// Auto-discovered by the module scan (singleton lifetime); the dispatcher routes the outbox-published event here.
/// </summary>
public sealed partial class OrderOpenedHandler(ILogger<OrderOpenedHandler> logger)
    : IIntegrationEventHandler<OrderOpenedIntegrationEvent>
{
    public Task HandleAsync(OrderOpenedIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        LogOrderOpened(logger, integrationEvent.OrderId, integrationEvent.RequesterUserId, integrationEvent.SchemaVersion);

        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Integration event: order {OrderId} opened by user {RequesterUserId} (schema v{SchemaVersion}).")]
    private static partial void LogOrderOpened(ILogger logger, int orderId, int requesterUserId, int schemaVersion);
}
