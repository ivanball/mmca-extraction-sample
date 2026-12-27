using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Application.UseCases.Markers;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;

namespace Contoso.Support.Orders.Application.Orders.UseCases.EditComment;

/// <summary>
/// Command to edit the body of an existing comment on a order. Carries the client's last-seen
/// concurrency token for the owning order (ADR-035), which the endpoint reads from the
/// <c>If-Match</c> header.
/// </summary>
[AuthorizationNotRequired("No permission of its own: every caller the endpoint admits (a signed-in one wherever the app has sign-in) may run this, and the app's query filters scope the rows it reaches. Implement IRequiresPermission to narrow it to a role.")]
public sealed record EditCommentCommand(
    OrderIdentifierType OrderId,
    OrderCommentId CommentId,
    string Body) : ICommand<Result>, ICacheInvalidating<Order>
{
    /// <summary>
    /// The client's last-seen concurrency token for the owning order (ADR-035). Concurrency is
    /// stamped on the aggregate root, which is also what the order read's <c>ETag</c> carries.
    /// Required: the endpoint is conditional, so a request that states no precondition is refused
    /// with 428 before a command is ever built.
    /// </summary>
    public required byte[] RowVersion { get; init; }
}
