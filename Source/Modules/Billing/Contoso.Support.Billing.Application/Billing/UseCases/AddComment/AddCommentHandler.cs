using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Crud;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Application.Billing.DTOs;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.Application.Billing.UseCases.AddComment;

/// <summary>
/// Appends a comment to a invoice. The canonical eager-load-then-mutate idiom for adding a child to
/// an aggregate is the framework's
/// <see cref="AddChildEntityHandlerBase{TCommand, TParent, TIdentifierType, TChild, TChildDTO}"/>:
/// load the invoice tracked and with its comments, fail with <c>NotFound</c> when it is gone,
/// delegate to the aggregate method that owns the invariant, save only on success, and answer with
/// the new comment's DTO.
/// </summary>
public sealed class AddCommentHandler(
    IUnitOfWork unitOfWork,
    InvoiceCommentDTOMapper commentDTOMapper)
    : AddChildEntityHandlerBase<AddCommentCommand, Invoice, InvoiceIdentifierType, InvoiceComment, InvoiceCommentDTO>(
        unitOfWork)
{
    /// <summary>
    /// The comments are eager-loaded because the aggregate's add rule reads the existing collection:
    /// naming the navigation is deliberate rather than inherited, which is why the base leaves it
    /// abstract.
    /// </summary>
    protected override IEnumerable<string> Includes => [nameof(Invoice.Comments)];

    /// <inheritdoc />
    protected override InvoiceIdentifierType ParentId(AddCommentCommand command) => command.InvoiceId;

    /// <inheritdoc />
    protected override Result<InvoiceComment> Apply(Invoice parent, AddCommentCommand command)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(command);

        return parent.AddComment(id: null, command.Body, command.AuthorUserId);
    }

    /// <inheritdoc />
    protected override InvoiceCommentDTO MapChild(InvoiceComment child) => commentDTOMapper.MapToDTO(child);
}
