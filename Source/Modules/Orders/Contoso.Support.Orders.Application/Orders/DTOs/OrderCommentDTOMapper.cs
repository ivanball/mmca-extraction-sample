using MMCA.Common.Application.Interfaces.Mapping;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;
using Riok.Mapperly.Abstractions;

namespace Contoso.Support.Orders.Application.Orders.DTOs;

/// <summary>
/// Maps <see cref="OrderComment"/> child entities to <see cref="OrderCommentDTO"/> (Mapperly).
/// </summary>
[Mapper]
public sealed partial class OrderCommentDTOMapper
    : IEntityDTOMapper<OrderComment, OrderCommentDTO, OrderCommentId>
{
    public partial OrderCommentDTO MapToDTO(OrderComment entity);

    public IReadOnlyCollection<OrderCommentDTO> MapToDTOs(IReadOnlyCollection<OrderComment> entityCollection)
    {
        ArgumentNullException.ThrowIfNull(entityCollection);
        return [.. entityCollection.Select(MapToDTO)];
    }
}
