using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Crud;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.Domain.Orders;

namespace Contoso.Support.Orders.Application.Orders.UseCases.EditComment;

/// <summary>
/// Edits a comment's body through the order aggregate. The load-mutate-save workflow is the
/// framework's <see cref="MutateEntityHandlerBase{TCommand, TEntity, TIdentifierType}"/>, whose bare
/// <see cref="Result"/> shape is the right one here: the caller needs success or the refused
/// invariant, not a re-rendered order.
/// </summary>
public sealed class EditCommentHandler(IUnitOfWork unitOfWork)
    : MutateEntityHandlerBase<EditCommentCommand, Order, OrderIdentifierType>(unitOfWork)
{
    /// <summary>
    /// The comments are eager-loaded because the aggregate searches that collection for the comment
    /// being edited: without them the edit would report a wrong <c>NotFound</c>.
    /// </summary>
    protected override IEnumerable<string> Includes => [nameof(Order.Comments)];

    /// <inheritdoc />
    protected override OrderIdentifierType EntityId(EditCommentCommand command) => command.OrderId;

    /// <summary>
    /// ADR-035: the concurrency token belongs to the aggregate ROOT, so a comment edit conditioned on
    /// a stale order version fails the save, which <c>[SupportsIfMatch]</c> answers as a 412.
    /// </summary>
    /// <param name="command">The command being handled.</param>
    /// <returns>The client's last-observed row version.</returns>
    protected override byte[]? RowVersion(EditCommentCommand command) => command.RowVersion;

    /// <inheritdoc />
    protected override Task<Result> MutateAsync(
        Order order,
        EditCommentCommand command,
        MutationContext context,
        CancellationToken cancellationToken) =>
        Task.FromResult(order.EditComment(command.CommentId, command.Body));
}
