using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MMCA.Common.Application.Interfaces.Events;
using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Application.Billing.UseCases.Create;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;
using Contoso.Support.Orders.Shared.Orders.IntegrationEvents;

namespace Contoso.Support.Billing.Application.Billing.IntegrationEventHandlers;

/// <summary>
/// Opens one invoice for every new order. This is the one place Billing reacts to Orders, and it knows
/// only the event from <c>Orders.Shared</c>: not the Orders tables, not its handlers, not its host. The
/// module scan finds it, and it runs the same way whether the event arrives in process or over a broker.
/// <para>
/// Handlers are singletons, so it opens a scope for each event. A broker can deliver an event more than
/// once, so it looks for the invoice first. A failure throws, which is what makes the transport try again.
/// </para>
/// </summary>
/// <param name="scopeFactory">Opens the scope each event is handled in.</param>
/// <param name="logger">The logger.</param>
public sealed partial class InvoiceNewOrderHandler(
    IServiceScopeFactory scopeFactory,
    ILogger<InvoiceNewOrderHandler> logger) : IIntegrationEventHandler<OrderOpenedIntegrationEvent>
{
    /// <summary>The title of the invoice opened for an order.</summary>
    /// <param name="orderId">The order.</param>
    /// <returns>The title.</returns>
    public static string TitleFor(OrderIdentifierType orderId) =>
        string.Create(CultureInfo.InvariantCulture, $"Order {orderId}");

    /// <inheritdoc />
    public async Task HandleAsync(OrderOpenedIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var title = TitleFor(integrationEvent.OrderId);
        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var invoices = scope.ServiceProvider.GetRequiredService<IUnitOfWork>().GetReadRepository<Invoice, InvoiceIdentifierType>();
            if (await invoices.ExistsAsync(invoice => invoice.Title == title, cancellationToken: cancellationToken).ConfigureAwait(false))
            {
                LogAlreadyInvoiced(logger, integrationEvent.OrderId);
                return;
            }

            var result = await scope.ServiceProvider
                .GetRequiredService<ICommandHandler<InvoiceCreateRequest, Result<InvoiceDTO>>>()
                .HandleAsync(
                    new InvoiceCreateRequest
                    {
                        Title = title,
                        Description = "Opened automatically when the order was opened.",
                        RequesterUserId = integrationEvent.RequesterUserId,
                    },
                    cancellationToken)
                .ConfigureAwait(false);

            if (!result.TryGetValue(out var created))
            {
                throw new InvalidOperationException(
                    $"No invoice was opened for {title}: {string.Join("; ", result.Errors.Select(error => error.Code))}");
            }

            LogInvoiced(logger, created.Id, integrationEvent.OrderId);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Opened invoice {InvoiceId} for order {OrderId}.")]
    private static partial void LogInvoiced(ILogger logger, int invoiceId, int orderId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Order {OrderId} already has an invoice; the event was delivered before.")]
    private static partial void LogAlreadyInvoiced(ILogger logger, int orderId);
}
