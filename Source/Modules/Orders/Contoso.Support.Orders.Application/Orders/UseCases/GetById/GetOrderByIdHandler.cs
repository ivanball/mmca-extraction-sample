using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.Application.Orders.DTOs;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;

namespace Contoso.Support.Orders.Application.Orders.UseCases.GetById;

/// <summary>
/// Loads a single order with its children (the list endpoint omits them) and maps it to a DTO.
/// </summary>
public sealed class GetOrderByIdHandler(IUnitOfWork unitOfWork, OrderDTOMapper dtoMapper)
    : IQueryHandler<GetOrderByIdQuery, Result<OrderDTO>>
{
    public async Task<Result<OrderDTO>> HandleAsync(GetOrderByIdQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        // A query handler asks the unit of work for the READ repository: GetRepository would hand back
        // the write surface (Add/Update/SaveChanges) this read has no business holding. The local is
        // typed to the narrow IEntityReader rather than the wide IReadRepository because a by-id
        // lookup is all this handler does, so the declaration states the access it actually needs.
        IEntityReader<Order, OrderIdentifierType> repository =
            unitOfWork.GetReadRepository<Order, OrderIdentifierType>();
        var order = await repository.GetByIdAsync(
            query.Id,
            includes: [nameof(Order.Comments)],
            asTracking: false,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        return order is null
            ? Result.Failure<OrderDTO>(
                Error.NotFound.WithSource(nameof(GetOrderByIdHandler)).WithTarget(nameof(Order)))
            : Result.Success(dtoMapper.MapToDTO(order));
    }
}
