using MMCA.Common.Application.Interfaces.Mapping;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Domain.Billing;

namespace Contoso.Support.Billing.Application.Billing.UseCases.Create;

/// <summary>
/// Maps a <see cref="InvoiceCreateRequest"/> to a new <see cref="Invoice"/> via the domain factory.
/// </summary>
public sealed class InvoiceCreateRequestMapper
    : IEntityRequestMapper<Invoice, InvoiceCreateRequest, InvoiceIdentifierType>
{
    public Task<Result<Invoice>> CreateEntityAsync(InvoiceCreateRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Kept on ONE line deliberately: some of these arguments are optional axes of the scaffold,
        // and a comma-separated argument list cannot lose a middle or last element to a whole-line
        // conditional. The reference repo's staging script rewrites this line per generated shape.
        return Task.FromResult(Invoice.Create(id: null, title: request.Title, description: request.Description, requesterUserId: request.RequesterUserId));
    }
}
