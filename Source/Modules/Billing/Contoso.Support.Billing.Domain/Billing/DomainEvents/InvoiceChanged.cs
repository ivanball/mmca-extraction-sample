using MMCA.Common.Domain.DomainEvents;
using MMCA.Common.Domain.Enums;

namespace Contoso.Support.Billing.Domain.Billing.DomainEvents;

/// <summary>
/// Domain event raised when a <c>Invoice</c> is opened, mutated, or deleted. Captured into the
/// outbox by <c>ApplicationDbContext.SaveChangesAsync</c> and dispatched after commit.
/// </summary>
/// <param name="State">The lifecycle state change (Added, Updated, or Deleted).</param>
/// <param name="InvoiceId">The affected invoice's identifier.</param>
public sealed record class InvoiceChanged(
    DomainEntityState State,
    InvoiceIdentifierType InvoiceId)
    : EntityChangedEvent<InvoiceIdentifierType>(State, InvoiceId);
