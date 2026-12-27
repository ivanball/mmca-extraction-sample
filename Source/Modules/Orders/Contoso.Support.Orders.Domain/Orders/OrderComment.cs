using MMCA.Common.Domain.Attributes;
using MMCA.Common.Domain.Entities;
using MMCA.Common.Domain.Extensions;
using MMCA.Common.Domain.Interfaces;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.Shared.Orders;

namespace Contoso.Support.Orders.Domain.Orders;

/// <summary>
/// A comment on a <see cref="Order"/>. Child entity of the Order aggregate; created and managed
/// through the aggregate root, never directly. Marked <see cref="ITenantEntity"/> so the child rows
/// carry the same isolation as the root; <see cref="IAuditedEntity"/> is deliberately NOT applied
/// here, because the audit trail records history per aggregate.
/// </summary>
[IdValueGenerated]
public sealed class OrderComment : AuditableBaseEntity<OrderCommentId>, ITenantEntity
{
    [Navigation]
    public Order? Order { get; private set; }

    // Owning tenant, stamped by the framework's tenant interceptor on insert (see Order.TenantId).
    public string TenantId { get; private set; } = string.Empty;

    public OrderIdentifierType OrderId { get; init; }

    public string Body { get; private set; }

    // The user id of the comment author: an Identity account id where the app has sign-in.
    public int AuthorUserId { get; private set; }

    private OrderComment(string body, int authorUserId)
    {
        Body = body;
        AuthorUserId = authorUserId;
    }

    public static Result<OrderComment> Create(
        OrderCommentId? id,
        string body,
        int authorUserId)
    {
        var validation = OrderInvariants.EnsureCommentBodyIsValid(body, nameof(Create));
        if (validation.IsFailure)
        {
            return Result.Failure<OrderComment>(validation.Errors);
        }

        bool isIdValueGenerated = typeof(OrderComment).IsIdValueGenerated;

        var comment = new OrderComment(body, authorUserId)
        {
            Id = isIdValueGenerated ? default : id!.Value,
        };

        return Result.Success(comment);
    }

    public Result EditBody(string body)
    {
        var validation = OrderInvariants.EnsureCommentBodyIsValid(body, nameof(EditBody));
        if (validation.IsFailure)
        {
            return validation;
        }

        Body = body;

        return Result.Success();
    }
}
