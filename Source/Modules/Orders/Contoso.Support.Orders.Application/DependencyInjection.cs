using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MMCA.Common.Application;
using MMCA.Common.Application.Interfaces.Mapping;
using MMCA.Common.Application.Services.Query;
using Contoso.Support.Orders.Application.Orders.UseCases.Create;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;
using Contoso.Support.Orders.Shared.Orders.IntegrationEvents;

namespace Contoso.Support.Orders.Application;

/// <summary>
/// Registers the Orders module application layer: the entity query service, the convention-scanned handlers, mappers, and validators, and the framework's generic write side.
/// </summary>
public static class DependencyInjection
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddModuleOrdersApplication()
        {
            // No navigation populator: eager loading goes through repository includes, and the
            // framework's AddApplication registers the open-generic null populator for every entity
            // (register a DeclarativeNavigationPopulator<Order> if a navigation ever crosses a data
            // source; startup fails naming it until one does).
            services.TryAddScoped<IEntityQueryService<Order, OrderDTO, OrderIdentifierType>,
                EntityQueryService<Order, OrderDTO, OrderIdentifierType>>();

            // Convention scan: command/query handlers, DTO/request mappers, update appliers,
            // validators, event handlers.
            services.ScanModuleApplicationServices<ClassReference>();

            // The framework's generic write side for the Order aggregate: one call closes the
            // create, update and delete handlers over the module's own types, and the mutation stays
            // on the aggregate, reached through the OrderUpdateApplier the scan picked up beside the
            // create mapper.
            //
            // The module keeps the create verb for itself: CreateOrderHandler publishes
            // OrderOpenedIntegrationEvent inside the create's transaction, dispatched after the commit.
            // The update verb too: OrderUpdateHandler eager-loads the children the response carries.
            // Call order does not decide that. The scan above appends its handlers, AddEntityCrud only
            // TryAdds its generic ones, and the container resolves the LAST registration for a
            // service, so the hand-written handlers win whichever of the two runs first. The real
            // hazard is a hand registration made with TryAdd AFTER this call: the verb is already
            // registered by then, so that TryAdd is a silent no-op and the generic handler keeps it.
            //
            // The call also registers the CommandRequestValidator bridge for the closed
            // UpdateEntityCommand<,,>, which is what keeps OrderUpdateRequestValidator running in the
            // validating decorator: the scan's own bridge only sees commands declared in THIS
            // assembly, and that command is declared in MMCA.Common.
            services.AddEntityCrud<Order, OrderDTO, OrderIdentifierType, OrderCreateRequest, OrderUpdateRequest>();

            // Outbound webhooks: the module publishes its existing opened event to subscribers as
            // order.opened, beside its own handler and with no change to it. Inert in a host that
            // does not call AddWebhooks(configuration) or leaves Webhooks:Enabled off.
            services.AddWebhookEvent<OrderOpenedIntegrationEvent>("order.opened");

            return services;
        }
    }
}
