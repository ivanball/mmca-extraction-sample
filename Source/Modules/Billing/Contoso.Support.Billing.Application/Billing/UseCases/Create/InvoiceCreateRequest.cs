using MMCA.Common.Application.Interfaces.Mapping;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Application.UseCases.Markers;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.Application.Billing.UseCases.Create;

/// <summary>
/// Command/request to open a new invoice. Used directly as the command (validated by the pipeline's
/// Validating decorator via <see cref="InvoiceCreateRequestValidator"/>); implements
/// <see cref="ICacheInvalidating{TEntity}"/> over <see cref="Invoice"/> so cached invoice reads are
/// evicted after a successful create; and implements <see cref="ITransactional"/> so the invoice insert
/// and the <c>InvoiceOpenedIntegrationEvent</c> that <see cref="CreateInvoiceHandler"/> publishes (its
/// outbox row, when an outbox is on) commit or roll back together, with the event dispatched only
/// after that commit.
/// </summary>
[AuthorizationNotRequired("No permission of its own: every caller the endpoint admits (a signed-in one wherever the app has sign-in) may run this, and the app's query filters scope the rows it reaches. Implement IRequiresPermission to narrow it to a role.")]
public record class InvoiceCreateRequest : ICreateRequest, ICommand<Result<InvoiceDTO>>, ICacheInvalidating<Invoice>, ITransactional
{
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required int RequesterUserId { get; init; }
}
