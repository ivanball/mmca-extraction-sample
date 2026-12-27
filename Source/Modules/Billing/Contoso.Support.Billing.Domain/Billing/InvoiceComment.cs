using MMCA.Common.Domain.Attributes;
using MMCA.Common.Domain.Entities;
using MMCA.Common.Domain.Extensions;
using MMCA.Common.Domain.Interfaces;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.Domain.Billing;

/// <summary>
/// A comment on a <see cref="Invoice"/>. Child entity of the Invoice aggregate; created and managed
/// through the aggregate root, never directly. Marked <see cref="ITenantEntity"/> so the child rows
/// carry the same isolation as the root; <see cref="IAuditedEntity"/> is deliberately NOT applied
/// here, because the audit trail records history per aggregate.
/// </summary>
[IdValueGenerated]
public sealed class InvoiceComment : AuditableBaseEntity<InvoiceCommentId>, ITenantEntity
{
    [Navigation]
    public Invoice? Invoice { get; private set; }

    // Owning tenant, stamped by the framework's tenant interceptor on insert (see Invoice.TenantId).
    public string TenantId { get; private set; } = string.Empty;

    public InvoiceIdentifierType InvoiceId { get; init; }

    public string Body { get; private set; }

    // The user id of the comment author: an Identity account id where the app has sign-in.
    public int AuthorUserId { get; private set; }

    private InvoiceComment(string body, int authorUserId)
    {
        Body = body;
        AuthorUserId = authorUserId;
    }

    public static Result<InvoiceComment> Create(
        InvoiceCommentId? id,
        string body,
        int authorUserId)
    {
        var validation = InvoiceInvariants.EnsureCommentBodyIsValid(body, nameof(Create));
        if (validation.IsFailure)
        {
            return Result.Failure<InvoiceComment>(validation.Errors);
        }

        bool isIdValueGenerated = typeof(InvoiceComment).IsIdValueGenerated;

        var comment = new InvoiceComment(body, authorUserId)
        {
            Id = isIdValueGenerated ? default : id!.Value,
        };

        return Result.Success(comment);
    }

    public Result EditBody(string body)
    {
        var validation = InvoiceInvariants.EnsureCommentBodyIsValid(body, nameof(EditBody));
        if (validation.IsFailure)
        {
            return validation;
        }

        Body = body;

        return Result.Success();
    }
}
