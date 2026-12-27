using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Application.UseCases.Markers;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.Application.Billing.UseCases.ChangeStatus;

/// <summary>
/// Command to change a invoice's lifecycle status. Evicts cached invoice reads on success.
/// Carries the client's last-seen concurrency token (ADR-035), which the endpoint reads from the
/// <c>If-Match</c> header.
/// </summary>
[AuthorizationNotRequired("No permission of its own: every caller the endpoint admits (a signed-in one wherever the app has sign-in) may run this, and the app's query filters scope the rows it reaches. Implement IRequiresPermission to narrow it to a role.")]
public sealed record ChangeInvoiceStatusCommand(InvoiceIdentifierType InvoiceId, InvoiceStatus Status)
    : ICommand<Result<InvoiceDTO>>, ICacheInvalidating<Invoice>
{
    /// <summary>
    /// The client's last-seen concurrency token (ADR-035). Required: the endpoint is conditional, so
    /// a request that states no precondition is refused with 428 before a command is ever built.
    /// </summary>
    public required byte[] RowVersion { get; init; }
}
