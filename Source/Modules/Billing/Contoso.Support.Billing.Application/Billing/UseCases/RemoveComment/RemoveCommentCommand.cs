using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Application.UseCases.Markers;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.Application.Billing.UseCases.RemoveComment;

/// <summary>
/// Command to remove (soft-delete) a comment from a invoice.
/// </summary>
[AuthorizationNotRequired("No permission of its own: every caller the endpoint admits (a signed-in one wherever the app has sign-in) may run this, and the app's query filters scope the rows it reaches. Implement IRequiresPermission to narrow it to a role.")]
public sealed record RemoveCommentCommand(
    InvoiceIdentifierType InvoiceId,
    InvoiceCommentId CommentId) : ICommand<Result>, ICacheInvalidating<Invoice>;
