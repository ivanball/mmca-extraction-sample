using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Application.UseCases.Markers;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.Application.Billing.UseCases.AddComment;

/// <summary>
/// Command to append a comment to an existing invoice. Implements
/// <see cref="ICacheInvalidating{TEntity}"/> over <see cref="Invoice"/> so cached invoice reads are
/// evicted after a successful add.
/// </summary>
[AuthorizationNotRequired("No permission of its own: every caller the endpoint admits (a signed-in one wherever the app has sign-in) may run this, and the app's query filters scope the rows it reaches. Implement IRequiresPermission to narrow it to a role.")]
public sealed record AddCommentCommand(InvoiceIdentifierType InvoiceId, string Body, int AuthorUserId)
    : ICommand<Result<InvoiceCommentDTO>>, ICacheInvalidating<Invoice>;
