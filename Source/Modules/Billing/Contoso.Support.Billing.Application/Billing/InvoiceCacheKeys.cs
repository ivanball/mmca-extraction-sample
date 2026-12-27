using MMCA.Common.Application.UseCases.Markers;
using Contoso.Support.Billing.Domain.Billing;

namespace Contoso.Support.Billing.Application.Billing;

/// <summary>
/// The prefix of every cache entry the Billing module writes. The framework's caching pair matches
/// <see cref="ICacheInvalidating.CachePrefix"/> on a command against
/// <see cref="IQueryCacheable.CacheKey"/> on a query by string prefix, with nothing at compile time to
/// catch a mismatch. The commands state no prefix: each implements
/// <see cref="ICacheInvalidating{TEntity}"/> over <see cref="Invoice"/>, which evicts
/// <see cref="EntityCachePrefix.For{TEntity}"/>, and each cacheable query builds its key as
/// <see cref="Prefix"/> (that same helper's value), its own name, and its inputs. A read
/// whose key does not start with <see cref="Prefix"/> is simply never evicted, and the defect surfaces later as a stale invoice rather than as a failure at the write.
/// </summary>
public static class InvoiceCacheKeys
{
    /// <summary>
    /// The prefix every invoice cache entry shares, and the prefix every invoice command invalidates:
    /// the framework's entity prefix for <see cref="Invoice"/>, so two modules cannot collide on a
    /// shared cache.
    /// </summary>
    public static string Prefix { get; } = EntityCachePrefix.For<Invoice>();
}
