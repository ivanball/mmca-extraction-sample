namespace Contoso.Support.Orders.API.Resources;

/// <summary>
/// Resource anchor type for the Orders module's error-code translations (ADR-027). Its <c>.resx</c>
/// siblings (<c>OrdersErrorResources.resx</c>, plus one per further language, such as <c>.es.resx</c>) are keyed by
/// domain error <c>Code</c> (e.g. <c>"Order.Title.Empty"</c>, see <c>OrderInvariants</c>) and resolved by
/// the shared <c>IErrorLocalizer</c> after the host registers this type via
/// <c>AddErrorResources&lt;OrdersErrorResources&gt;()</c>. The length limits are baked into the values
/// because they are compile-time constants (<c>OrderInvariants.TitleMaxLength</c> etc.); an unmapped
/// code degrades gracefully to its English message.
/// </summary>
public sealed class OrdersErrorResources;
