using System.Globalization;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Application.UseCases.Markers;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.Application.Billing.UseCases.GetById;

/// <summary>
/// Query for a single invoice including its (non-deleted) children.
/// <para>
/// This is the read half of the framework's caching pair. Implementing
/// <see cref="IQueryCacheable"/> puts the query behind <c>CachingQueryDecorator</c>: the first call
/// runs the handler and stores the result, later calls are served from the cache without touching
/// the database, and every invoice command (each implements <c>ICacheInvalidating&lt;Invoice&gt;</c>,
/// whose prefix is <see cref="InvoiceCacheKeys.Prefix"/>) evicts the entry after it succeeds. Without a cacheable
/// read on the other side those commands invalidate nothing, which is exactly how an extension
/// point ends up shipped but undemonstrated.
/// </para>
/// <para>
/// The duration is a staleness budget, not a performance knob. A write that goes through the
/// pipeline evicts the entry immediately, so the budget only bounds the window for changes that
/// bypass the pipeline (a migration, a manual edit, another writer against the same database).
/// </para>
/// </summary>
/// <param name="Id">The invoice identifier.</param>
[AuthorizationNotRequired("No permission of its own: every caller the endpoint admits (a signed-in one wherever the app has sign-in) may run this, and the app's query filters scope the rows it reaches. Implement IRequiresPermission to narrow it to a role.")]
public sealed record GetInvoiceByIdQuery(InvoiceIdentifierType Id) : IQuery<Result<InvoiceDTO>>, IQueryCacheable
{
    /// <summary>
    /// Gets the cache key: the prefix every invoice command evicts, then this query's own name, then
    /// every input that changes the result. The name keeps two queries of the module that take the
    /// same input apart; without it one would be served the other's cached answer.
    /// </summary>
    public string CacheKey =>
        string.Create(CultureInfo.InvariantCulture, $"{InvoiceCacheKeys.Prefix}{nameof(GetInvoiceByIdQuery)}:{Id}");

    /// <inheritdoc />
    public TimeSpan CacheDuration => TimeSpan.FromMinutes(5);
}
