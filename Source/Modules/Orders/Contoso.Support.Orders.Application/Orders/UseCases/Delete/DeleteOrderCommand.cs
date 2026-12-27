using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Application.UseCases.Markers;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.Domain.Orders;

namespace Contoso.Support.Orders.Application.Orders.UseCases.Delete;

/// <summary>
/// Command to soft-delete a order (and cascade-soft-delete its children). Evicts cached reads on success.
/// </summary>
[AuthorizationNotRequired("No permission of its own: every caller the endpoint admits (a signed-in one wherever the app has sign-in) may run this, and the app's query filters scope the rows it reaches. Implement IRequiresPermission to narrow it to a role.")]
public sealed record DeleteOrderCommand(OrderIdentifierType OrderId) : ICommand<Result>, ICacheInvalidating<Order>;
