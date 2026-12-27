using MMCA.Common.Application.Interfaces.Events;
using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.Interfaces.Mapping;
using MMCA.Common.Application.UseCases.Crud;
using Contoso.Support.Orders.Application.Orders.DTOs;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;
using Contoso.Support.Orders.Shared.Orders.IntegrationEvents;

namespace Contoso.Support.Orders.Application.Orders.UseCases.Create;

/// <summary>
/// Opens a new order. The create workflow itself (map the request through the domain factory,
/// persist via the unit of work, which stamps audit fields and dispatches domain events, then map
/// the refreshed DTO) is the framework's
/// <see cref="CreateEntityHandlerBase{TCreateRequest, TEntity, TIdentifierType, TEntityDTO}"/>, so
/// this handler carries only what is genuinely its own: the
/// <see cref="OrderOpenedIntegrationEvent"/> published for cross-module/cross-service consumers.
/// Wrapped by the decorator pipeline (logging, caching, validating, transactional) once
/// <c>AddApplicationDecorators()</c> runs; the request's <c>ITransactional</c> marker is what makes the
/// transactional decorator open a transaction around it.
/// </summary>
public sealed class CreateOrderHandler(
    IUnitOfWork unitOfWork,
    IEntityRequestMapper<Order, OrderCreateRequest, OrderIdentifierType> requestMapper,
    IEventBus eventBus,
    OrderDTOMapper dtoMapper)
    : CreateEntityHandlerBase<OrderCreateRequest, Order, OrderIdentifierType, OrderDTO>(
        unitOfWork, requestMapper, dtoMapper)
{
    /// <summary>
    /// Runs after the save, so the database-generated order id is populated, but BEFORE the commit:
    /// <see cref="OrderCreateRequest"/> is <c>ITransactional</c>, so the transaction decorator commits
    /// only after this handler returns. With an outbox (always the case over a broker) the publish
    /// therefore writes the event's outbox row inside the same transaction as the order, and either
    /// way the bus defers the dispatch (in-process today, the broker processor's wake once Orders is
    /// extracted, with no handler code change) until that transaction commits. Consumers see the event
    /// only for a order that committed, and a rollback drops both the order and the event.
    /// <para>
    /// <c>PublishForAsync</c> names the entity the event belongs with, so the outbox row is written to
    /// the database that entity lives in. With one module that is the only database there is; once a
    /// second module has its own, an owner-less <c>PublishAsync</c> would write to the one source the
    /// host configures (<c>Outbox:DatabaseName</c>), a second commit beside the entity's.
    /// <c>OwnerRoutedMessagingTests</c> holds every module publish to this form.
    /// </para>
    /// </summary>
    /// <param name="entity">The persisted order.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    protected override Task OnCreatedAsync(Order entity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);

        return eventBus.PublishForAsync<Order>(
            new OrderOpenedIntegrationEvent(entity.Id, entity.RequesterUserId),
            cancellationToken);
    }
}
