using System.Globalization;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using MMCA.Common.API.Concurrency;
using MMCA.Common.API.Controllers;
using MMCA.Common.API.Idempotency;
using MMCA.Common.API.Pagination;
using MMCA.Common.Application.Interfaces.Mapping;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Application.UseCases.Crud;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Application.Billing.UseCases.AddComment;
using Contoso.Support.Billing.Application.Billing.UseCases.ChangeStatus;
using Contoso.Support.Billing.Application.Billing.UseCases.Create;
using Contoso.Support.Billing.Application.Billing.UseCases.Delete;
using Contoso.Support.Billing.Application.Billing.UseCases.EditComment;
using Contoso.Support.Billing.Application.Billing.UseCases.GetById;
using Contoso.Support.Billing.Application.Billing.UseCases.RemoveComment;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.API.Controllers;

/// <summary>
/// REST API for support billing. Read endpoints (GetAll / paged) come from
/// <see cref="EntityControllerBase{TEntity, TDTO, TId}"/>; the write operations inject their
/// handlers directly. Failures map to RFC 9457 ProblemDetails via <c>HandleFailure</c>.
/// </summary>
[ApiController]
[Route("[controller]")]
[ApiVersion("1.0")]
// Every action needs a signed-in caller: the app's Identity module issues the token (or, after an
// extraction, the issuer named by Authentication:JwtBearer:Authority), and the app's query filters
// scope each read and write it makes. Add a policy here to narrow it further.
[Authorize]
// Opts in to the framework's cursor-paged list read, GET Billing/cursor (newest first by id), which
// the UI's invoice list pages through with "load more". Without it the inherited action is removed.
[SupportsCursorPaging]
public sealed class BillingController(
    IEntityQueryService<Invoice, InvoiceDTO, InvoiceIdentifierType> queryService,
    IQueryHandler<GetInvoiceByIdQuery, Result<InvoiceDTO>> getByIdHandler,
    ICommandHandler<InvoiceCreateRequest, Result<InvoiceDTO>> createHandler,
    ICommandHandler<UpdateEntityCommand<Invoice, InvoiceUpdateRequest, InvoiceIdentifierType>, Result<InvoiceDTO>> updateHandler,
    ICommandHandler<ChangeInvoiceStatusCommand, Result<InvoiceDTO>> changeStatusHandler,
    ICommandHandler<DeleteInvoiceCommand, Result> deleteHandler,
    ICommandHandler<AddCommentCommand, Result<InvoiceCommentDTO>> addCommentHandler,
    ICommandHandler<EditCommentCommand, Result> editCommentHandler,
    ICommandHandler<RemoveCommentCommand, Result> removeCommentHandler,
    ILogger<BillingController> logger)
    : EntityControllerBase<Invoice, InvoiceDTO, InvoiceIdentifierType>(queryService, logger)
{
    // Billing are the shared queue, not per-user rows: every caller of this controller already lists them all (only the EF query filters scope them), so the export mirrors GET /Billing.
    protected override bool AllowUnscopedExport => true;

    /// <summary>Gets a single invoice by id, with its children.</summary>
    [HttpGet("{id}/details")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<InvoiceDTO>> GetDetailsAsync(
        InvoiceIdentifierType id,
        CancellationToken cancellationToken)
    {
        var result = await getByIdHandler.HandleAsync(new GetInvoiceByIdQuery(id), cancellationToken).ConfigureAwait(false);
        return result.IsFailure ? HandleFailure(result.Errors) : Ok(result.Value);
    }

    /// <summary>
    /// Opens a new invoice. <c>[Idempotent]</c> puts the action behind the <c>Idempotency-Key</c>
    /// replay contract, so a client that retries a timed-out POST gets the original response
    /// replayed instead of opening a second invoice. Callers that send no key are unaffected.
    /// </summary>
    [HttpPost]
    [Idempotent]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<InvoiceDTO>> CreateAsync(
        InvoiceCreateRequest request,
        CancellationToken cancellationToken)
    {
        var result = await createHandler.HandleAsync(request, cancellationToken).ConfigureAwait(false);
        if (!result.TryGetValue(out var dto))
        {
            return HandleFailure(result.Errors);
        }

        // Build a relative Location URI directly rather than CreatedAtAction(nameof(GetByIdAsync), ...):
        // route-link generation against the versioned base GetById route throws "No route matches the
        // supplied values".
        var locationUri = new Uri(string.Create(CultureInfo.InvariantCulture, $"Billing/{dto.Id}"), UriKind.Relative);
        return Created(locationUri, dto);
    }

    /// <summary>
    /// Updates a invoice's editable details. <c>[SupportsIfMatch]</c> makes the write conditional:
    /// the caller states the concurrency token as an <c>If-Match</c> header (the <c>ETag</c> the
    /// read returned), a missing header answers 428 before the action runs, and a stale token
    /// answers 412 (ADR-035). The body never carries the token.
    /// <para>
    /// The command is the framework's generic <c>UpdateEntityCommand</c>, constructed here rather
    /// than mapped: it carries the request whole, so the action names no invoice field. The framework
    /// helper states the decoded token on the command, dispatches it, and answers 200 with the
    /// refreshed invoice and its <c>ETag</c>, so a client can chain its next conditional write without
    /// a second read. <c>[SupportsIfMatch]</c> documents the 412 and 428 answers itself.
    /// <c>[Idempotent]</c> answers a repeat of the same request with the first answer: without it, a
    /// retry after a lost answer would meet the version its own first try moved, and be refused.
    /// </para>
    /// </summary>
    [HttpPut("{id}")]
    [Idempotent]
    [SupportsIfMatch]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult<InvoiceDTO>> UpdateAsync(
        InvoiceIdentifierType id,
        InvoiceUpdateRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return HandleConditionalCommandWithResponseAsync(
            updateHandler,
            token => new UpdateEntityCommand<Invoice, InvoiceUpdateRequest, InvoiceIdentifierType>(id, request, token),
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Changes a invoice's status. A conditional write through <c>If-Match</c>, same contract as the
    /// details update (ADR-035), answered with the refreshed invoice and its <c>ETag</c>.
    /// </summary>
    [HttpPut("{id}/status")]
    [Idempotent]
    [SupportsIfMatch]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult<InvoiceDTO>> ChangeStatusAsync(
        InvoiceIdentifierType id,
        ChangeInvoiceStatusRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return HandleConditionalCommandWithResponseAsync(
            changeStatusHandler,
            token => new ChangeInvoiceStatusCommand(id, request.Status) { RowVersion = token },
            cancellationToken: cancellationToken);
    }

    /// <summary>Soft-deletes a invoice, cascading to its children.</summary>
    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteAsync(
        InvoiceIdentifierType id,
        CancellationToken cancellationToken)
    {
        var result = await deleteHandler.HandleAsync(new DeleteInvoiceCommand(id), cancellationToken).ConfigureAwait(false);
        return result.IsFailure ? HandleFailure(result.Errors) : NoContent();
    }

    /// <summary>
    /// Adds a comment to a invoice. <c>[Idempotent]</c> for the same reason the create action is: a
    /// retried POST must not append the same comment twice.
    /// </summary>
    [HttpPost("{id}/comments")]
    [Idempotent]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<InvoiceCommentDTO>> AddCommentAsync(
        InvoiceIdentifierType id,
        AddCommentRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = await addCommentHandler.HandleAsync(
            new AddCommentCommand(id, request.Body, request.AuthorUserId),
            cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return HandleFailure(result.Errors);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Edits the body of an existing comment. A conditional write through <c>If-Match</c>, stating
    /// the owning invoice's token (ADR-035).
    /// </summary>
    [HttpPut("{id}/comments/{commentId}")]
    [Idempotent]
    [SupportsIfMatch]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> EditCommentAsync(
        InvoiceIdentifierType id,
        InvoiceCommentId commentId,
        EditCommentRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await HandleConditionalCommandAsync(
            editCommentHandler,
            token => new EditCommentCommand(id, commentId, request.Body) { RowVersion = token },
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Removes (soft-deletes) a comment from a invoice.</summary>
    [HttpDelete("{id}/comments/{commentId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveCommentAsync(
        InvoiceIdentifierType id,
        InvoiceCommentId commentId,
        CancellationToken cancellationToken)
    {
        var result = await removeCommentHandler.HandleAsync(
            new RemoveCommentCommand(id, commentId),
            cancellationToken).ConfigureAwait(false);
        return result.IsFailure ? HandleFailure(result.Errors) : NoContent();
    }
}
