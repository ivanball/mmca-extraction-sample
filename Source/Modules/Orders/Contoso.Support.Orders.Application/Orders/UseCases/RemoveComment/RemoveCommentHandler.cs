using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Crud;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.Domain.Orders;

namespace Contoso.Support.Orders.Application.Orders.UseCases.RemoveComment;

/// <summary>
/// Removes (soft-deletes) a comment through the order aggregate. The framework's
/// <see cref="RemoveChildEntityHandlerBase{TCommand, TParent, TIdentifierType}"/> is the
/// load-mutate-save pipeline with the child collection made a required include, because a remove
/// that cannot see the collection cannot find the comment and reports a wrong <c>NotFound</c>.
/// </summary>
public sealed class RemoveCommentHandler(IUnitOfWork unitOfWork)
    : RemoveChildEntityHandlerBase<RemoveCommentCommand, Order, OrderIdentifierType>(unitOfWork)
{
    /// <inheritdoc />
    protected override IEnumerable<string> Includes => [nameof(Order.Comments)];

    /// <inheritdoc />
    protected override OrderIdentifierType EntityId(RemoveCommentCommand command) => command.OrderId;

    /// <inheritdoc />
    protected override Task<Result> MutateAsync(
        Order order,
        RemoveCommentCommand command,
        MutationContext context,
        CancellationToken cancellationToken) =>
        Task.FromResult(order.RemoveComment(command.CommentId));
}
