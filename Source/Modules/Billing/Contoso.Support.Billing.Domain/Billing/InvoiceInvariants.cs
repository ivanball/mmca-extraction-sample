using MMCA.Common.Domain.Invariants;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.Domain.Billing;

/// <summary>
/// Business invariants for the <c>Invoice</c> aggregate. Each method returns a <see cref="Result"/>
/// so callers can compose them with <see cref="Result.Combine(System.ReadOnlySpan{Result})"/>.
/// The string checks delegate to the framework's <see cref="CommonInvariants"/> helpers, so each
/// field reports a distinct empty vs too-long error; only the app-specific rules live here. The
/// length constants come from the wire contract (<see cref="InvoiceDTO"/>), where the UI reads them too.
/// </summary>
public static class InvoiceInvariants
{
    public const int TitleMaxLength = InvoiceDTO.TitleMaxLength;
    public const int DescriptionMaxLength = InvoiceDTO.DescriptionMaxLength;
    public const int CommentBodyMaxLength = InvoiceCommentDTO.BodyMaxLength;

    public static Result EnsureTitleIsValid(string title, string source)
        => Result.Combine(
            CommonInvariants.EnsureStringIsNotEmpty(title, "Invoice.Title.Empty", "Invoice title cannot be empty.", source, nameof(title)),
            CommonInvariants.EnsureStringMaxLength(title, TitleMaxLength, "Invoice.Title.TooLong", $"Invoice title cannot exceed {TitleMaxLength} characters.", source, nameof(title)));

    public static Result EnsureDescriptionIsValid(string description, string source)
        => Result.Combine(
            CommonInvariants.EnsureStringIsNotEmpty(description, "Invoice.Description.Empty", "Invoice description cannot be empty.", source, nameof(description)),
            CommonInvariants.EnsureStringMaxLength(description, DescriptionMaxLength, "Invoice.Description.TooLong", $"Invoice description cannot exceed {DescriptionMaxLength} characters.", source, nameof(description)));

    public static Result EnsureCommentBodyIsValid(string body, string source)
        => Result.Combine(
            CommonInvariants.EnsureStringIsNotEmpty(body, "Invoice.Comment.Body.Empty", "Comment body cannot be empty.", source, nameof(body)),
            CommonInvariants.EnsureStringMaxLength(body, CommentBodyMaxLength, "Invoice.Comment.Body.TooLong", $"Comment body cannot exceed {CommentBodyMaxLength} characters.", source, nameof(body)));

    public static Result EnsureStatusAllowsComments(InvoiceLifecycle status, string source)
        => status is { IsLocked: true }
            ? Result.Failure(Error.Invariant(
                code: "Invoice.Closed",
                message: "Comments cannot be added to a closed invoice.",
                source: source,
                target: nameof(status)))
            : Result.Success();
}
