using MMCA.Common.Application.Interfaces.Mapping;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.Domain.Orders;

namespace Contoso.Support.Orders.Application.Orders.UseCases.Create;

/// <summary>
/// Maps a <see cref="OrderCreateRequest"/> to a new <see cref="Order"/> via the domain factory.
/// </summary>
public sealed class OrderCreateRequestMapper
    : IEntityRequestMapper<Order, OrderCreateRequest, OrderIdentifierType>
{
    public Task<Result<Order>> CreateEntityAsync(OrderCreateRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Kept on ONE line deliberately: some of these arguments are optional axes of the scaffold,
        // and a comma-separated argument list cannot lose a middle or last element to a whole-line
        // conditional. The reference repo's staging script rewrites this line per generated shape.
        return Task.FromResult(Order.Create(id: null, title: request.Title, description: request.Description, requesterUserId: request.RequesterUserId));
    }
}
