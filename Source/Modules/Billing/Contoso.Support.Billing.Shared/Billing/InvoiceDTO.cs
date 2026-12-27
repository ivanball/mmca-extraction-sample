using MMCA.Common.Shared.DTOs;

namespace Contoso.Support.Billing.Shared.Billing;

/// <summary>
/// Read model for a <c>Invoice</c> aggregate returned by the API. Exposes the current
/// <see cref="RowVersion"/> so a client can state it as the <c>If-Match</c> precondition of its next
/// write (ADR-035).
/// </summary>
public record class InvoiceDTO : IBaseDTO<InvoiceIdentifierType>, IConcurrencyAware
{
    /// <summary>
    /// The longest title a invoice accepts. Declared here, on the wire contract, so the UI can cap its
    /// input boxes at the same value the domain invariant, the validators and the column enforce
    /// (<c>InvoiceInvariants</c> takes its constant from this one).
    /// </summary>
    public const int TitleMaxLength = 200;

    /// <summary>The longest description a invoice accepts; see <see cref="TitleMaxLength"/>.</summary>
    public const int DescriptionMaxLength = 4000;

    public required InvoiceIdentifierType Id { get; init; }

    /// <inheritdoc />
    public required byte[] RowVersion { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required InvoiceStatus Status { get; init; }
    public required int RequesterUserId { get; init; }
    public IReadOnlyCollection<InvoiceCommentDTO> Comments { get; init; } = [];
}
