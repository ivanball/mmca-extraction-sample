using MMCA.Common.Application.Interfaces.Mapping;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.Application.Billing.UseCases.Update;

/// <summary>
/// Applies a <see cref="InvoiceUpdateRequest"/> to a loaded <see cref="Invoice"/> by delegating to the
/// aggregate's guarded <see cref="Invoice.UpdateDetails"/> method, so the framework's generic
/// <c>UpdateEntityHandler</c> never has to know a invoice field name.
/// </summary>
/// <remarks>
/// This is the write-side twin of <see cref="Create.InvoiceCreateRequestMapper"/>: the mapper owns
/// "request to a NEW aggregate", the applier owns "request onto an EXISTING one". Both are picked up
/// by <c>ScanModuleApplicationServices</c>, so the module writes the class and registers nothing.
/// The invariants and the <c>InvoiceChanged</c> domain event stay inside the aggregate method; a
/// property assignment here would bypass both.
/// </remarks>
public sealed class InvoiceUpdateApplier
    : IEntityUpdateApplier<Invoice, InvoiceUpdateRequest, InvoiceIdentifierType>
{
    /// <inheritdoc />
    public Task<Result> ApplyAsync(
        Invoice entity,
        InvoiceUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(request);

        return Task.FromResult(entity.UpdateDetails(request.Title, request.Description));
    }
}
