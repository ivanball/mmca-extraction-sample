using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Application.UseCases.Markers;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;

namespace Contoso.Support.Orders.Application.Orders.UseCases.AddComment;

/// <summary>
/// Command to append a comment to an existing order. Implements
/// <see cref="ICacheInvalidating{TEntity}"/> over <see cref="Order"/> so cached order reads are
/// evicted after a successful add.
/// </summary>
[AuthorizationNotRequired("No permission of its own: every caller the endpoint admits (a signed-in one wherever the app has sign-in) may run this, and the app's query filters scope the rows it reaches. Implement IRequiresPermission to narrow it to a role.")]
public sealed record AddCommentCommand(OrderIdentifierType OrderId, string Body, int AuthorUserId)
    : ICommand<Result<OrderCommentDTO>>, ICacheInvalidating<Order>;
