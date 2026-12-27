using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Application.Billing.DTOs;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.Application.Billing.UseCases.GetById;

/// <summary>
/// Loads a single invoice with its children (the list endpoint omits them) and maps it to a DTO.
/// </summary>
public sealed class GetInvoiceByIdHandler(IUnitOfWork unitOfWork, InvoiceDTOMapper dtoMapper)
    : IQueryHandler<GetInvoiceByIdQuery, Result<InvoiceDTO>>
{
    public async Task<Result<InvoiceDTO>> HandleAsync(GetInvoiceByIdQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        // A query handler asks the unit of work for the READ repository: GetRepository would hand back
        // the write surface (Add/Update/SaveChanges) this read has no business holding. The local is
        // typed to the narrow IEntityReader rather than the wide IReadRepository because a by-id
        // lookup is all this handler does, so the declaration states the access it actually needs.
        IEntityReader<Invoice, InvoiceIdentifierType> repository =
            unitOfWork.GetReadRepository<Invoice, InvoiceIdentifierType>();
        var invoice = await repository.GetByIdAsync(
            query.Id,
            includes: [nameof(Invoice.Comments)],
            asTracking: false,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        return invoice is null
            ? Result.Failure<InvoiceDTO>(
                Error.NotFound.WithSource(nameof(GetInvoiceByIdHandler)).WithTarget(nameof(Invoice)))
            : Result.Success(dtoMapper.MapToDTO(invoice));
    }
}
