using MMCA.Common.Application.Interfaces.Mapping;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;
using Riok.Mapperly.Abstractions;

namespace Contoso.Support.Billing.Application.Billing.DTOs;

/// <summary>
/// Maps the <see cref="Invoice"/> aggregate to <see cref="InvoiceDTO"/> (Mapperly).
/// Child comment mapping is delegated to <see cref="InvoiceCommentDTOMapper"/>.
/// </summary>
[Mapper]
public sealed partial class InvoiceDTOMapper
    : IEntityDTOMapper<Invoice, InvoiceDTO, InvoiceIdentifierType>
{
    // A field plus an explicit constructor rather than a primary-constructor parameter: the child
    // axis is optional in the scaffold, and a whole-line region can drop a field and a constructor
    // where it could not drop one parameter out of a declaration line.
    [UseMapper]
    private readonly InvoiceCommentDTOMapper _invoiceCommentDTOMapper;

    public InvoiceDTOMapper(InvoiceCommentDTOMapper invoiceCommentDTOMapper)
        => _invoiceCommentDTOMapper = invoiceCommentDTOMapper;

    public partial InvoiceDTO MapToDTO(Invoice entity);

    public IReadOnlyCollection<InvoiceDTO> MapToDTOs(IReadOnlyCollection<Invoice> entityCollection)
    {
        ArgumentNullException.ThrowIfNull(entityCollection);
        return [.. entityCollection.Select(MapToDTO)];
    }

    // The outbound conversion point: the aggregate's lifecycle member becomes the wire enum the DTO
    // carries, so the API keeps answering with numbers.
    private static InvoiceStatus MapStatus(InvoiceLifecycle status) => status.ToContract();
}
