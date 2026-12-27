using MMCA.Common.Application.Interfaces.Mapping;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;

namespace Contoso.Support.Orders.Application.Orders.UseCases.Update;

/// <summary>
/// Applies a <see cref="OrderUpdateRequest"/> to a loaded <see cref="Order"/> by delegating to the
/// aggregate's guarded <see cref="Order.UpdateDetails"/> method, so the framework's generic
/// <c>UpdateEntityHandler</c> never has to know a order field name.
/// </summary>
/// <remarks>
/// This is the write-side twin of <see cref="Create.OrderCreateRequestMapper"/>: the mapper owns
/// "request to a NEW aggregate", the applier owns "request onto an EXISTING one". Both are picked up
/// by <c>ScanModuleApplicationServices</c>, so the module writes the class and registers nothing.
/// The invariants and the <c>OrderChanged</c> domain event stay inside the aggregate method; a
/// property assignment here would bypass both.
/// </remarks>
public sealed class OrderUpdateApplier
    : IEntityUpdateApplier<Order, OrderUpdateRequest, OrderIdentifierType>
{
    /// <inheritdoc />
    public Task<Result> ApplyAsync(
        Order entity,
        OrderUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(request);

        return Task.FromResult(entity.UpdateDetails(request.Title, request.Description));
    }
}
