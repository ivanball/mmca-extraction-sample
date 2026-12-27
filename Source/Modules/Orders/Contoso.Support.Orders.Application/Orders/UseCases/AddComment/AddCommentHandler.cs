using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Crud;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.Application.Orders.DTOs;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;

namespace Contoso.Support.Orders.Application.Orders.UseCases.AddComment;

/// <summary>
/// Appends a comment to a order. The canonical eager-load-then-mutate idiom for adding a child to
/// an aggregate is the framework's
/// <see cref="AddChildEntityHandlerBase{TCommand, TParent, TIdentifierType, TChild, TChildDTO}"/>:
/// load the order tracked and with its comments, fail with <c>NotFound</c> when it is gone,
/// delegate to the aggregate method that owns the invariant, save only on success, and answer with
/// the new comment's DTO.
/// </summary>
public sealed class AddCommentHandler(
    IUnitOfWork unitOfWork,
    OrderCommentDTOMapper commentDTOMapper)
    : AddChildEntityHandlerBase<AddCommentCommand, Order, OrderIdentifierType, OrderComment, OrderCommentDTO>(
        unitOfWork)
{
    /// <summary>
    /// The comments are eager-loaded because the aggregate's add rule reads the existing collection:
    /// naming the navigation is deliberate rather than inherited, which is why the base leaves it
    /// abstract.
    /// </summary>
    protected override IEnumerable<string> Includes => [nameof(Order.Comments)];

    /// <inheritdoc />
    protected override OrderIdentifierType ParentId(AddCommentCommand command) => command.OrderId;

    /// <inheritdoc />
    protected override Result<OrderComment> Apply(Order parent, AddCommentCommand command)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(command);

        return parent.AddComment(id: null, command.Body, command.AuthorUserId);
    }

    /// <inheritdoc />
    protected override OrderCommentDTO MapChild(OrderComment child) => commentDTOMapper.MapToDTO(child);
}
