using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.Domain.Orders;

namespace Contoso.Support.Orders.Application.Orders.UseCases.Delete;

/// <summary>
/// Soft-deletes a order through the aggregate root (loaded tracked with its children so the cascade
/// soft-deletes them too). The EF global query filter then excludes it from subsequent reads.
/// </summary>
public sealed class DeleteOrderHandler(IUnitOfWork unitOfWork)
    : ICommandHandler<DeleteOrderCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteOrderCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var repository = unitOfWork.GetRepository<Order, OrderIdentifierType>();
        var order = await repository.GetByIdAsync(
            command.OrderId,
            includes: [nameof(Order.Comments)],
            asTracking: true,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Result.Failure(
                Error.NotFound.WithSource(nameof(DeleteOrderHandler)).WithTarget(nameof(Order)));
        }

        var result = order.Delete();
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
