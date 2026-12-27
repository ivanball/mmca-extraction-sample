namespace Contoso.Support.Billing.Shared.Billing;

/// <summary>
/// Request body for appending a comment to a invoice (the invoice id comes from the route).
/// </summary>
/// <param name="Body">The comment text.</param>
/// <param name="AuthorUserId">The user id of the comment author.</param>
public sealed record AddCommentRequest(string Body, int AuthorUserId);
