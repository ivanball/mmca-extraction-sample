namespace Contoso.Support.Billing.Shared.Billing;

/// <summary>
/// Lifecycle status of a support invoice.
/// </summary>
public enum InvoiceStatus
{
    Open = 0,
    InProgress = 1,
    Resolved = 2,
    Closed = 3,
}
