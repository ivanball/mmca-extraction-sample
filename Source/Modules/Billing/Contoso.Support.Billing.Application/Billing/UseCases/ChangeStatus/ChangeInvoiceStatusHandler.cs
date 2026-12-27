using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Crud;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Application.Billing.DTOs;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.Application.Billing.UseCases.ChangeStatus;

/// <summary>
/// Changes a invoice's status through the aggregate root, then returns the refreshed DTO. The
/// load-mutate-save workflow (load tracked with the includes the mutation needs, fail with
/// <c>NotFound</c> when the invoice is gone, stamp the concurrency token, save only when the domain
/// method succeeded) is the framework's
/// <see cref="MutateEntityHandlerBase{TCommand, TEntity, TIdentifierType, TEntityDTO}"/>; the
/// overrides below are the only per-use-case parts.
/// </summary>
public sealed class ChangeInvoiceStatusHandler(IUnitOfWork unitOfWork, InvoiceDTOMapper dtoMapper)
    : MutateEntityHandlerBase<ChangeInvoiceStatusCommand, Invoice, InvoiceIdentifierType, InvoiceDTO>(
        unitOfWork, dtoMapper)
{
    /// <summary>
    /// The comments are eager-loaded because the DTO this handler answers with carries them: a
    /// no-include load would return a invoice whose comment list is empty.
    /// </summary>
    protected override IEnumerable<string> Includes => [nameof(Invoice.Comments)];

    /// <inheritdoc />
    protected override InvoiceIdentifierType EntityId(ChangeInvoiceStatusCommand command) => command.InvoiceId;

    /// <summary>
    /// ADR-035: the base stamps the client's last-seen rowversion back as the original, so a
    /// conflicting concurrent edit fails the save, which <c>[SupportsIfMatch]</c> answers as a 412.
    /// </summary>
    /// <param name="command">The command being handled.</param>
    /// <returns>The client's last-observed row version.</returns>
    protected override byte[]? RowVersion(ChangeInvoiceStatusCommand command) => command.RowVersion;

    /// <summary>
    /// Resolves the wire status into the aggregate's <see cref="InvoiceLifecycle"/> (the one inbound
    /// conversion point) and applies it. A value no member carries fails as is.
    /// </summary>
    /// <param name="invoice">The tracked invoice.</param>
    /// <param name="command">The command being handled.</param>
    /// <param name="context">Values passed from the load to the hooks; not used here.</param>
    /// <param name="cancellationToken">Unused; the mutation is synchronous.</param>
    /// <returns>The result of the domain method, or the resolution failure.</returns>
    protected override Task<Result> MutateAsync(
        Invoice invoice,
        ChangeInvoiceStatusCommand command,
        MutationContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        ArgumentNullException.ThrowIfNull(command);

        var lifecycle = InvoiceLifecycle.FromContract(command.Status);
        return Task.FromResult(lifecycle.TryGetValue(out var status)
            ? invoice.ChangeStatus(status)
            : Result.Failure(lifecycle.Errors));
    }
}
