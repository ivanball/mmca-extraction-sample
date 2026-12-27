using MMCA.Common.Domain.Attributes;
using MMCA.Common.Domain.DomainEvents;

namespace Contoso.Support.Billing.Shared.Billing.IntegrationEvents;

/// <summary>
/// Raised when a invoice is opened. Lives in the Shared layer so other modules (or extracted
/// services) can consume it without referencing Billing.Domain. Carries the framework
/// <see cref="BaseIntegrationEvent.SchemaVersion"/> (default 1, ADR-010): a breaking change uses a
/// new event type plus an upcaster, never a silent reshape of this contract.
/// </summary>
/// <param name="InvoiceId">The newly opened invoice's database-generated identifier.</param>
/// <param name="RequesterUserId">The user who opened the invoice.</param>
[EventName("Billing.InvoiceOpened.v1")]
public sealed record class InvoiceOpenedIntegrationEvent(InvoiceIdentifierType InvoiceId, int RequesterUserId)
    : BaseIntegrationEvent;
