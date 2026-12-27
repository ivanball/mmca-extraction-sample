using MMCA.Common.Application.Interfaces.Mapping;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;
using Riok.Mapperly.Abstractions;

namespace Contoso.Support.Orders.Application.Orders.DTOs;

/// <summary>
/// Maps the <see cref="Order"/> aggregate to <see cref="OrderDTO"/> (Mapperly).
/// Child comment mapping is delegated to <see cref="OrderCommentDTOMapper"/>.
/// </summary>
[Mapper]
public sealed partial class OrderDTOMapper
    : IEntityDTOMapper<Order, OrderDTO, OrderIdentifierType>
{
    // A field plus an explicit constructor rather than a primary-constructor parameter: the child
    // axis is optional in the scaffold, and a whole-line region can drop a field and a constructor
    // where it could not drop one parameter out of a declaration line.
    [UseMapper]
    private readonly OrderCommentDTOMapper _orderCommentDTOMapper;

    public OrderDTOMapper(OrderCommentDTOMapper orderCommentDTOMapper)
        => _orderCommentDTOMapper = orderCommentDTOMapper;

    public partial OrderDTO MapToDTO(Order entity);

    public IReadOnlyCollection<OrderDTO> MapToDTOs(IReadOnlyCollection<Order> entityCollection)
    {
        ArgumentNullException.ThrowIfNull(entityCollection);
        return [.. entityCollection.Select(MapToDTO)];
    }

    // The outbound conversion point: the aggregate's lifecycle member becomes the wire enum the DTO
    // carries, so the API keeps answering with numbers.
    private static OrderStatus MapStatus(OrderLifecycle status) => status.ToContract();
}
