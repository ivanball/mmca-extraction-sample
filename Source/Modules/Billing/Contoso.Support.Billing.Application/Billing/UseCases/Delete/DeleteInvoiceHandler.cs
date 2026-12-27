using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Domain.Billing;

namespace Contoso.Support.Billing.Application.Billing.UseCases.Delete;

/// <summary>
/// Soft-deletes a invoice through the aggregate root (loaded tracked with its children so the cascade
/// soft-deletes them too). The EF global query filter then excludes it from subsequent reads.
/// </summary>
public sealed class DeleteInvoiceHandler(IUnitOfWork unitOfWork)
    : ICommandHandler<DeleteInvoiceCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteInvoiceCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var repository = unitOfWork.GetRepository<Invoice, InvoiceIdentifierType>();
        var invoice = await repository.GetByIdAsync(
            command.InvoiceId,
            includes: [nameof(Invoice.Comments)],
            asTracking: true,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (invoice is null)
        {
            return Result.Failure(
                Error.NotFound.WithSource(nameof(DeleteInvoiceHandler)).WithTarget(nameof(Invoice)));
        }

        var result = invoice.Delete();
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
