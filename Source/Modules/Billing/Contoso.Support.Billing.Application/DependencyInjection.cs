using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MMCA.Common.Application;
using MMCA.Common.Application.Interfaces.Mapping;
using MMCA.Common.Application.Services.Query;
using Contoso.Support.Billing.Application.Billing.UseCases.Create;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;
using Contoso.Support.Billing.Shared.Billing.IntegrationEvents;

namespace Contoso.Support.Billing.Application;

/// <summary>
/// Registers the Billing module application layer: the entity query service, the convention-scanned handlers, mappers, and validators, and the framework's generic write side.
/// </summary>
public static class DependencyInjection
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddModuleBillingApplication()
        {
            // No navigation populator: eager loading goes through repository includes, and the
            // framework's AddApplication registers the open-generic null populator for every entity
            // (register a DeclarativeNavigationPopulator<Invoice> if a navigation ever crosses a data
            // source; startup fails naming it until one does).
            services.TryAddScoped<IEntityQueryService<Invoice, InvoiceDTO, InvoiceIdentifierType>,
                EntityQueryService<Invoice, InvoiceDTO, InvoiceIdentifierType>>();

            // Convention scan: command/query handlers, DTO/request mappers, update appliers,
            // validators, event handlers.
            services.ScanModuleApplicationServices<ClassReference>();

            // The framework's generic write side for the Invoice aggregate: one call closes the
            // create, update and delete handlers over the module's own types, and the mutation stays
            // on the aggregate, reached through the InvoiceUpdateApplier the scan picked up beside the
            // create mapper.
            //
            // The module keeps the create verb for itself: CreateInvoiceHandler publishes
            // InvoiceOpenedIntegrationEvent inside the create's transaction, dispatched after the commit.
            // The update verb too: InvoiceUpdateHandler eager-loads the children the response carries.
            // Call order does not decide that. The scan above appends its handlers, AddEntityCrud only
            // TryAdds its generic ones, and the container resolves the LAST registration for a
            // service, so the hand-written handlers win whichever of the two runs first. The real
            // hazard is a hand registration made with TryAdd AFTER this call: the verb is already
            // registered by then, so that TryAdd is a silent no-op and the generic handler keeps it.
            //
            // The call also registers the CommandRequestValidator bridge for the closed
            // UpdateEntityCommand<,,>, which is what keeps InvoiceUpdateRequestValidator running in the
            // validating decorator: the scan's own bridge only sees commands declared in THIS
            // assembly, and that command is declared in MMCA.Common.
            services.AddEntityCrud<Invoice, InvoiceDTO, InvoiceIdentifierType, InvoiceCreateRequest, InvoiceUpdateRequest>();

            // Outbound webhooks: the module publishes its existing opened event to subscribers as
            // invoice.opened, beside its own handler and with no change to it. Inert in a host that
            // does not call AddWebhooks(configuration) or leaves Webhooks:Enabled off.
            services.AddWebhookEvent<InvoiceOpenedIntegrationEvent>("invoice.opened");

            return services;
        }
    }
}
