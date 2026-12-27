using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Crud;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Domain.Billing;

namespace Contoso.Support.Billing.Application.Billing.UseCases.RemoveComment;

/// <summary>
/// Removes (soft-deletes) a comment through the invoice aggregate. The framework's
/// <see cref="RemoveChildEntityHandlerBase{TCommand, TParent, TIdentifierType}"/> is the
/// load-mutate-save pipeline with the child collection made a required include, because a remove
/// that cannot see the collection cannot find the comment and reports a wrong <c>NotFound</c>.
/// </summary>
public sealed class RemoveCommentHandler(IUnitOfWork unitOfWork)
    : RemoveChildEntityHandlerBase<RemoveCommentCommand, Invoice, InvoiceIdentifierType>(unitOfWork)
{
    /// <inheritdoc />
    protected override IEnumerable<string> Includes => [nameof(Invoice.Comments)];

    /// <inheritdoc />
    protected override InvoiceIdentifierType EntityId(RemoveCommentCommand command) => command.InvoiceId;

    /// <inheritdoc />
    protected override Task<Result> MutateAsync(
        Invoice invoice,
        RemoveCommentCommand command,
        MutationContext context,
        CancellationToken cancellationToken) =>
        Task.FromResult(invoice.RemoveComment(command.CommentId));
}
