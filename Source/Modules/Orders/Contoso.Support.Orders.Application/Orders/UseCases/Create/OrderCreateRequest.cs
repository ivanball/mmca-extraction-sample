using MMCA.Common.Application.Interfaces.Mapping;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Application.UseCases.Markers;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;

namespace Contoso.Support.Orders.Application.Orders.UseCases.Create;

/// <summary>
/// Command/request to open a new order. Used directly as the command (validated by the pipeline's
/// Validating decorator via <see cref="OrderCreateRequestValidator"/>); implements
/// <see cref="ICacheInvalidating{TEntity}"/> over <see cref="Order"/> so cached order reads are
/// evicted after a successful create; and implements <see cref="ITransactional"/> so the order insert
/// and the <c>OrderOpenedIntegrationEvent</c> that <see cref="CreateOrderHandler"/> publishes (its
/// outbox row, when an outbox is on) commit or roll back together, with the event dispatched only
/// after that commit.
/// </summary>
[AuthorizationNotRequired("No permission of its own: every caller the endpoint admits (a signed-in one wherever the app has sign-in) may run this, and the app's query filters scope the rows it reaches. Implement IRequiresPermission to narrow it to a role.")]
public record class OrderCreateRequest : ICreateRequest, ICommand<Result<OrderDTO>>, ICacheInvalidating<Order>, ITransactional
{
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required int RequesterUserId { get; init; }
}
