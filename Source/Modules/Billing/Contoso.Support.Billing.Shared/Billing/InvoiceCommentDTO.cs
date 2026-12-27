using MMCA.Common.Shared.DTOs;

namespace Contoso.Support.Billing.Shared.Billing;

/// <summary>
/// Read model for a <c>InvoiceComment</c> child entity.
/// </summary>
public record class InvoiceCommentDTO : IBaseDTO<InvoiceCommentId>
{
    /// <summary>
    /// The longest body a child entry accepts. Declared on the wire contract so the UI caps its input
    /// boxes at the value the domain invariant, the validators and the column enforce.
    /// </summary>
    public const int BodyMaxLength = 4000;

    public required InvoiceCommentId Id { get; init; }
    public required string Body { get; init; }
    public required int AuthorUserId { get; init; }
}
