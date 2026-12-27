using MMCA.Common.Application.Interfaces.Mapping;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;
using Riok.Mapperly.Abstractions;

namespace Contoso.Support.Billing.Application.Billing.DTOs;

/// <summary>
/// Maps <see cref="InvoiceComment"/> child entities to <see cref="InvoiceCommentDTO"/> (Mapperly).
/// </summary>
[Mapper]
public sealed partial class InvoiceCommentDTOMapper
    : IEntityDTOMapper<InvoiceComment, InvoiceCommentDTO, InvoiceCommentId>
{
    public partial InvoiceCommentDTO MapToDTO(InvoiceComment entity);

    public IReadOnlyCollection<InvoiceCommentDTO> MapToDTOs(IReadOnlyCollection<InvoiceComment> entityCollection)
    {
        ArgumentNullException.ThrowIfNull(entityCollection);
        return [.. entityCollection.Select(MapToDTO)];
    }
}
