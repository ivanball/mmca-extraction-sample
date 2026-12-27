using MMCA.Common.Domain.Attributes;
using MMCA.Common.Domain.Entities;
using MMCA.Common.Domain.Enums;
using MMCA.Common.Domain.Extensions;
using MMCA.Common.Domain.Interfaces;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.Domain.Orders.DomainEvents;
using Contoso.Support.Orders.Shared.Orders;

namespace Contoso.Support.Orders.Domain.Orders;

/// <summary>
/// Support-order aggregate root. Created through the <see cref="Create"/> factory (returns a
/// <see cref="Result{T}"/>), mutated through guarded methods that raise <see cref="OrderChanged"/>
/// domain events.
/// Comments are growable children managed via <see cref="AddComment"/>.
/// Marked <see cref="IAuditedEntity"/> (field-level change history) and <see cref="ITenantEntity"/>
/// (per-tenant row isolation). The first is inert until the host calls <c>AddAuditTrail</c>. The
/// second is not: its column and query filter are always in the model, and until a tenant is resolved
/// (<c>AddMultiTenancy</c>) a read finds no rows and a save is refused.
/// </summary>
[IdValueGenerated]
public sealed class Order : AuditableAggregateRootEntity<OrderIdentifierType>, IAuditedEntity, ITenantEntity
{
    public string Title { get; private set; }

    // Owning tenant. Written by the framework's tenant interceptor on insert from the tenant resolved
    // for the request (claim, then X-Tenant-Id header); domain code never assigns it.
    public string TenantId { get; private set; } = string.Empty;
    public string Description { get; private set; }
    public OrderLifecycle Status { get; private set; }

    // The user id of the requester: an Identity account id where the app has sign-in.
    public int RequesterUserId { get; private set; }

    private readonly List<OrderComment> _comments = [];

    [Navigation(IsCollection = true)]
    public IReadOnlyCollection<OrderComment> Comments => _comments.AsReadOnly();

    private Order(string title, string description, int requesterUserId)
    {
        Title = title;
        Description = description;
        RequesterUserId = requesterUserId;
        Status = OrderLifecycle.Open;
    }

    public static Result<Order> Create(OrderIdentifierType? id, string title, string description, int requesterUserId)
    {
        var validation = Result.Combine(OrderInvariants.EnsureTitleIsValid(title, nameof(Create)), OrderInvariants.EnsureDescriptionIsValid(description, nameof(Create)));
        if (validation.IsFailure)
        {
            return Result.Failure<Order>(validation.Errors);
        }

        bool isIdValueGenerated = typeof(Order).IsIdValueGenerated;

        var order = new Order(title, description, requesterUserId)
        {
            Id = isIdValueGenerated ? default : id!.Value,
        };

        // No "Added" domain event here: the Id is database-generated (still 0 at this point), so an
        // event captured now would carry a meaningless id. Creation is signalled by the
        // OrderOpenedIntegrationEvent that CreateOrderHandler publishes after the save, with the
        // real id, in the same transaction; it is dispatched once that transaction commits.
        return Result.Success(order);
    }

    public Result<OrderComment> AddComment(
        OrderCommentId? id,
        string body,
        int authorUserId)
    {
        var validation = OrderInvariants.EnsureStatusAllowsComments(Status, nameof(AddComment));
        if (validation.IsFailure)
        {
            return Result.Failure<OrderComment>(validation.Errors);
        }

        var commentResult = OrderComment.Create(id, body, authorUserId);
        if (!commentResult.TryGetValue(out var comment))
        {
            return Result.Failure<OrderComment>(commentResult.Errors);
        }

        _comments.Add(comment);
        AddDomainEvent(new OrderChanged(DomainEntityState.Updated, Id));

        return Result.Success(comment);
    }

    public Result UpdateDetails(string title, string description)
    {
        var validation = Result.Combine(OrderInvariants.EnsureTitleIsValid(title, nameof(UpdateDetails)), OrderInvariants.EnsureDescriptionIsValid(description, nameof(UpdateDetails)));
        if (validation.IsFailure)
        {
            return validation;
        }

        Title = title;
        Description = description;
        AddDomainEvent(new OrderChanged(DomainEntityState.Updated, Id));

        return Result.Success();
    }

    public Result EditComment(OrderCommentId commentId, string body)
    {
        var statusValidation = OrderInvariants.EnsureStatusAllowsComments(Status, nameof(EditComment));
        if (statusValidation.IsFailure)
        {
            return statusValidation;
        }

        var commentResult = GetChildOrNotFound(_comments, commentId, nameof(EditComment));
        if (!commentResult.TryGetValue(out var comment))
        {
            return Result.Failure(commentResult.Errors);
        }

        var editResult = comment.EditBody(body);
        if (editResult.IsFailure)
        {
            return editResult;
        }

        AddDomainEvent(new OrderChanged(DomainEntityState.Updated, Id));

        return Result.Success();
    }

    public Result RemoveComment(OrderCommentId commentId)
    {
        var statusValidation = OrderInvariants.EnsureStatusAllowsComments(Status, nameof(RemoveComment));
        if (statusValidation.IsFailure)
        {
            return statusValidation;
        }

        // The framework helper is the lookup plus the child's own Delete(), with the same NotFound
        // failure the lookup alone would have produced. The removed comment comes back in the result
        // rather than being consumed there, because which domain event a removal raises is aggregate
        // vocabulary: the helper owns the mechanics, this method owns the meaning.
        var commentResult = RemoveChildOrNotFound(_comments, commentId, nameof(RemoveComment));
        if (commentResult.IsFailure)
        {
            return Result.Failure(commentResult.Errors);
        }

        AddDomainEvent(new OrderChanged(DomainEntityState.Updated, Id));

        return Result.Success();
    }

    public Result ChangeStatus(OrderLifecycle newStatus)
    {
        ArgumentNullException.ThrowIfNull(newStatus);

        if (Status.Equals(newStatus))
        {
            return Result.Success();
        }

        Status = newStatus;
        AddDomainEvent(new OrderChanged(DomainEntityState.Updated, Id));

        return Result.Success();
    }

    public override Result Delete()
    {
        var result = base.Delete();
        if (result.IsFailure)
        {
            return result;
        }

        foreach (var comment in _comments.Where(c => !c.IsDeleted))
        {
            comment.Delete();
        }

        AddDomainEvent(new OrderChanged(DomainEntityState.Deleted, Id));

        return result;
    }
}
