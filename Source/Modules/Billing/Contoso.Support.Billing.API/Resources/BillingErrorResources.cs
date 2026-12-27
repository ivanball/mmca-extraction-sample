namespace Contoso.Support.Billing.API.Resources;

/// <summary>
/// Resource anchor type for the Billing module's error-code translations (ADR-027). Its <c>.resx</c>
/// siblings (<c>BillingErrorResources.resx</c>, plus one per further language, such as <c>.es.resx</c>) are keyed by
/// domain error <c>Code</c> (e.g. <c>"Invoice.Title.Empty"</c>, see <c>InvoiceInvariants</c>) and resolved by
/// the shared <c>IErrorLocalizer</c> after the host registers this type via
/// <c>AddErrorResources&lt;BillingErrorResources&gt;()</c>. The length limits are baked into the values
/// because they are compile-time constants (<c>InvoiceInvariants.TitleMaxLength</c> etc.); an unmapped
/// code degrades gracefully to its English message.
/// </summary>
public sealed class BillingErrorResources;
