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
using Contoso.Support.Orders.Application.Orders.UseCases.AddComment;
using Contoso.Support.Orders.Application.Orders.UseCases.ChangeStatus;
using Contoso.Support.Orders.Application.Orders.UseCases.Create;
using Contoso.Support.Orders.Application.Orders.UseCases.Delete;
using Contoso.Support.Orders.Application.Orders.UseCases.EditComment;
using Contoso.Support.Orders.Application.Orders.UseCases.GetById;
using Contoso.Support.Orders.Application.Orders.UseCases.RemoveComment;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;

namespace Contoso.Support.Orders.API.Controllers;

/// <summary>
/// REST API for support orders. Read endpoints (GetAll / paged) come from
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
// Opts in to the framework's cursor-paged list read, GET Orders/cursor (newest first by id), which
// the UI's order list pages through with "load more". Without it the inherited action is removed.
[SupportsCursorPaging]
public sealed class OrdersController(
    IEntityQueryService<Order, OrderDTO, OrderIdentifierType> queryService,
    IQueryHandler<GetOrderByIdQuery, Result<OrderDTO>> getByIdHandler,
    ICommandHandler<OrderCreateRequest, Result<OrderDTO>> createHandler,
    ICommandHandler<UpdateEntityCommand<Order, OrderUpdateRequest, OrderIdentifierType>, Result<OrderDTO>> updateHandler,
    ICommandHandler<ChangeOrderStatusCommand, Result<OrderDTO>> changeStatusHandler,
    ICommandHandler<DeleteOrderCommand, Result> deleteHandler,
    ICommandHandler<AddCommentCommand, Result<OrderCommentDTO>> addCommentHandler,
    ICommandHandler<EditCommentCommand, Result> editCommentHandler,
    ICommandHandler<RemoveCommentCommand, Result> removeCommentHandler,
    ILogger<OrdersController> logger)
    : EntityControllerBase<Order, OrderDTO, OrderIdentifierType>(queryService, logger)
{
    // Orders are the shared queue, not per-user rows: every caller of this controller already lists them all (only the EF query filters scope them), so the export mirrors GET /Orders.
    protected override bool AllowUnscopedExport => true;

    /// <summary>Gets a single order by id, with its children.</summary>
    [HttpGet("{id}/details")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OrderDTO>> GetDetailsAsync(
        OrderIdentifierType id,
        CancellationToken cancellationToken)
    {
        var result = await getByIdHandler.HandleAsync(new GetOrderByIdQuery(id), cancellationToken).ConfigureAwait(false);
        return result.IsFailure ? HandleFailure(result.Errors) : Ok(result.Value);
    }

    /// <summary>
    /// Opens a new order. <c>[Idempotent]</c> puts the action behind the <c>Idempotency-Key</c>
    /// replay contract, so a client that retries a timed-out POST gets the original response
    /// replayed instead of opening a second order. Callers that send no key are unaffected.
    /// </summary>
    [HttpPost]
    [Idempotent]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<OrderDTO>> CreateAsync(
        OrderCreateRequest request,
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
        var locationUri = new Uri(string.Create(CultureInfo.InvariantCulture, $"Orders/{dto.Id}"), UriKind.Relative);
        return Created(locationUri, dto);
    }

    /// <summary>
    /// Updates a order's editable details. <c>[SupportsIfMatch]</c> makes the write conditional:
    /// the caller states the concurrency token as an <c>If-Match</c> header (the <c>ETag</c> the
    /// read returned), a missing header answers 428 before the action runs, and a stale token
    /// answers 412 (ADR-035). The body never carries the token.
    /// <para>
    /// The command is the framework's generic <c>UpdateEntityCommand</c>, constructed here rather
    /// than mapped: it carries the request whole, so the action names no order field. The framework
    /// helper states the decoded token on the command, dispatches it, and answers 200 with the
    /// refreshed order and its <c>ETag</c>, so a client can chain its next conditional write without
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
    public Task<ActionResult<OrderDTO>> UpdateAsync(
        OrderIdentifierType id,
        OrderUpdateRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return HandleConditionalCommandWithResponseAsync(
            updateHandler,
            token => new UpdateEntityCommand<Order, OrderUpdateRequest, OrderIdentifierType>(id, request, token),
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Changes a order's status. A conditional write through <c>If-Match</c>, same contract as the
    /// details update (ADR-035), answered with the refreshed order and its <c>ETag</c>.
    /// </summary>
    [HttpPut("{id}/status")]
    [Idempotent]
    [SupportsIfMatch]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult<OrderDTO>> ChangeStatusAsync(
        OrderIdentifierType id,
        ChangeOrderStatusRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return HandleConditionalCommandWithResponseAsync(
            changeStatusHandler,
            token => new ChangeOrderStatusCommand(id, request.Status) { RowVersion = token },
            cancellationToken: cancellationToken);
    }

    /// <summary>Soft-deletes a order, cascading to its children.</summary>
    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteAsync(
        OrderIdentifierType id,
        CancellationToken cancellationToken)
    {
        var result = await deleteHandler.HandleAsync(new DeleteOrderCommand(id), cancellationToken).ConfigureAwait(false);
        return result.IsFailure ? HandleFailure(result.Errors) : NoContent();
    }

    /// <summary>
    /// Adds a comment to a order. <c>[Idempotent]</c> for the same reason the create action is: a
    /// retried POST must not append the same comment twice.
    /// </summary>
    [HttpPost("{id}/comments")]
    [Idempotent]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OrderCommentDTO>> AddCommentAsync(
        OrderIdentifierType id,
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
    /// the owning order's token (ADR-035).
    /// </summary>
    [HttpPut("{id}/comments/{commentId}")]
    [Idempotent]
    [SupportsIfMatch]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> EditCommentAsync(
        OrderIdentifierType id,
        OrderCommentId commentId,
        EditCommentRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await HandleConditionalCommandAsync(
            editCommentHandler,
            token => new EditCommentCommand(id, commentId, request.Body) { RowVersion = token },
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Removes (soft-deletes) a comment from a order.</summary>
    [HttpDelete("{id}/comments/{commentId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveCommentAsync(
        OrderIdentifierType id,
        OrderCommentId commentId,
        CancellationToken cancellationToken)
    {
        var result = await removeCommentHandler.HandleAsync(
            new RemoveCommentCommand(id, commentId),
            cancellationToken).ConfigureAwait(false);
        return result.IsFailure ? HandleFailure(result.Errors) : NoContent();
    }
}
