namespace Contoso.Support.Orders.Shared.Orders;

/// <summary>
/// Request body for editing a comment's body (the order id and comment id come from the route).
/// It carries no optimistic-concurrency token: the caller states the owning order's version in the
/// <c>If-Match</c> header (ADR-035). Concurrency is an aggregate-level invariant here, so an edit
/// conditioned on a stale order version is rejected rather than silently applied.
/// </summary>
/// <param name="Body">The new comment text.</param>
public sealed record EditCommentRequest(string Body);
