using MMCA.Common.Domain.Invariants;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.Shared.Orders;

namespace Contoso.Support.Orders.Domain.Orders;

/// <summary>
/// Business invariants for the <c>Order</c> aggregate. Each method returns a <see cref="Result"/>
/// so callers can compose them with <see cref="Result.Combine(System.ReadOnlySpan{Result})"/>.
/// The string checks delegate to the framework's <see cref="CommonInvariants"/> helpers, so each
/// field reports a distinct empty vs too-long error; only the app-specific rules live here. The
/// length constants come from the wire contract (<see cref="OrderDTO"/>), where the UI reads them too.
/// </summary>
public static class OrderInvariants
{
    public const int TitleMaxLength = OrderDTO.TitleMaxLength;
    public const int DescriptionMaxLength = OrderDTO.DescriptionMaxLength;
    public const int CommentBodyMaxLength = OrderCommentDTO.BodyMaxLength;

    public static Result EnsureTitleIsValid(string title, string source)
        => Result.Combine(
            CommonInvariants.EnsureStringIsNotEmpty(title, "Order.Title.Empty", "Order title cannot be empty.", source, nameof(title)),
            CommonInvariants.EnsureStringMaxLength(title, TitleMaxLength, "Order.Title.TooLong", $"Order title cannot exceed {TitleMaxLength} characters.", source, nameof(title)));

    public static Result EnsureDescriptionIsValid(string description, string source)
        => Result.Combine(
            CommonInvariants.EnsureStringIsNotEmpty(description, "Order.Description.Empty", "Order description cannot be empty.", source, nameof(description)),
            CommonInvariants.EnsureStringMaxLength(description, DescriptionMaxLength, "Order.Description.TooLong", $"Order description cannot exceed {DescriptionMaxLength} characters.", source, nameof(description)));

    public static Result EnsureCommentBodyIsValid(string body, string source)
        => Result.Combine(
            CommonInvariants.EnsureStringIsNotEmpty(body, "Order.Comment.Body.Empty", "Comment body cannot be empty.", source, nameof(body)),
            CommonInvariants.EnsureStringMaxLength(body, CommentBodyMaxLength, "Order.Comment.Body.TooLong", $"Comment body cannot exceed {CommentBodyMaxLength} characters.", source, nameof(body)));

    public static Result EnsureStatusAllowsComments(OrderLifecycle status, string source)
        => status is { IsLocked: true }
            ? Result.Failure(Error.Invariant(
                code: "Order.Closed",
                message: "Comments cannot be added to a closed order.",
                source: source,
                target: nameof(status)))
            : Result.Success();
}
