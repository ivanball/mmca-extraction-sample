using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using MMCA.Common.API.Concurrency;
using MMCA.Common.Application.Interfaces.Mapping;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Application.UseCases.Crud;
using MMCA.Common.Shared.Abstractions;
using MMCA.Common.Shared.Http;
using Contoso.Support.Orders.API.Controllers;
using Contoso.Support.Orders.Application.Orders.UseCases.AddComment;
using Contoso.Support.Orders.Application.Orders.UseCases.ChangeStatus;
using Contoso.Support.Orders.Application.Orders.UseCases.Create;
using Contoso.Support.Orders.Application.Orders.UseCases.Delete;
using Contoso.Support.Orders.Application.Orders.UseCases.EditComment;
using Contoso.Support.Orders.Application.Orders.UseCases.GetById;
using Contoso.Support.Orders.Application.Orders.UseCases.RemoveComment;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;
using Moq;

namespace Contoso.Support.Architecture.Tests.Orders;

/// <summary>
/// Pins the conditional writes of <see cref="OrdersController"/> once they run through the framework's
/// helpers on <c>ApiControllerBase</c> (item 8): the <c>If-Match</c> token the attribute decoded reaches
/// the command, a write that answers with the refreshed order also answers with that order's
/// <c>ETag</c> (so a client can chain its next conditional write without a second read), and a write
/// that answers 204 carries no tag.
/// <para>
/// The controller is built over mocked handlers and a bare <see cref="DefaultHttpContext"/> holding the
/// decoded token where <see cref="SupportsIfMatchAttribute"/> puts it, so no host, no database and no
/// request pipeline is involved.
/// </para>
/// </summary>
public sealed class OrdersControllerConditionalWriteTests
{
    private const OrderIdentifierType OrderId = 7;

    private static readonly byte[] IfMatchToken = [1, 2, 3, 4, 5, 6, 7, 8];

    private static readonly byte[] RefreshedRowVersion = [8, 7, 6, 5, 4, 3, 2, 1];

    private readonly Mock<ICommandHandler<UpdateEntityCommand<Order, OrderUpdateRequest, OrderIdentifierType>, Result<OrderDTO>>> _update = new();

    private readonly Mock<ICommandHandler<ChangeOrderStatusCommand, Result<OrderDTO>>> _changeStatus = new();

    private readonly Mock<ICommandHandler<EditCommentCommand, Result>> _editChild = new();

    [Fact]
    public async Task UpdateAsync_PassesTheIfMatchTokenToTheCommand()
    {
        var refreshed = NewOrderDTO(RefreshedRowVersion);
        _update
            .Setup(h => h.HandleAsync(
                It.IsAny<UpdateEntityCommand<Order, OrderUpdateRequest, OrderIdentifierType>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success(refreshed));
        var controller = CreateController();

        await controller.UpdateAsync(OrderId, NewUpdateRequest(), TestContext.Current.CancellationToken);

        _update.Verify(
            h => h.HandleAsync(
                It.Is<UpdateEntityCommand<Order, OrderUpdateRequest, OrderIdentifierType>>(c =>
                    c.Id == OrderId && c.RowVersion.SequenceEqual(IfMatchToken)),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_Success_Returns200WithTheOrder_AndItsETag()
    {
        var refreshed = NewOrderDTO(RefreshedRowVersion);
        _update
            .Setup(h => h.HandleAsync(
                It.IsAny<UpdateEntityCommand<Order, OrderUpdateRequest, OrderIdentifierType>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success(refreshed));
        var controller = CreateController();

        var response = await controller.UpdateAsync(OrderId, NewUpdateRequest(), TestContext.Current.CancellationToken);

        response.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(refreshed);
        controller.Response.Headers[ConcurrencyETag.ETagHeaderName].ToString().Should().Be(
            ConcurrencyETag.Format(RefreshedRowVersion),
            "the refreshed order's token is the precondition of the caller's next write");
    }

    [Fact]
    public async Task ChangeStatusAsync_PassesTheIfMatchTokenToTheCommand()
    {
        var refreshed = NewOrderDTO(RefreshedRowVersion);
        _changeStatus
            .Setup(h => h.HandleAsync(It.IsAny<ChangeOrderStatusCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success(refreshed));
        var controller = CreateController();

        await controller.ChangeStatusAsync(
            OrderId,
            new ChangeOrderStatusRequest(OrderStatus.Resolved),
            TestContext.Current.CancellationToken);

        _changeStatus.Verify(
            h => h.HandleAsync(
                It.Is<ChangeOrderStatusCommand>(c =>
                    c.OrderId == OrderId && c.Status == OrderStatus.Resolved && c.RowVersion.SequenceEqual(IfMatchToken)),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ChangeStatusAsync_Success_Returns200WithTheOrder_AndItsETag()
    {
        var refreshed = NewOrderDTO(RefreshedRowVersion);
        _changeStatus
            .Setup(h => h.HandleAsync(It.IsAny<ChangeOrderStatusCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success(refreshed));
        var controller = CreateController();

        var response = await controller.ChangeStatusAsync(
            OrderId,
            new ChangeOrderStatusRequest(OrderStatus.Resolved),
            TestContext.Current.CancellationToken);

        response.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(refreshed);
        controller.Response.Headers[ConcurrencyETag.ETagHeaderName].ToString().Should().Be(
            ConcurrencyETag.Format(RefreshedRowVersion),
            "the refreshed order's token is the precondition of the caller's next write");
    }

    [Fact]
    public async Task EditCommentAsync_Success_Returns204_WithoutETag_AndPassesTheToken()
    {
        _editChild
            .Setup(h => h.HandleAsync(It.IsAny<EditCommentCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        var controller = CreateController();

        var response = await controller.EditCommentAsync(
            OrderId,
            default,
            new EditCommentRequest("Rebooted, still offline."),
            TestContext.Current.CancellationToken);

        response.Should().BeOfType<NoContentResult>();
        controller.Response.Headers.ContainsKey(ConcurrencyETag.ETagHeaderName).Should().BeFalse(
            "a 204 carries no body, so there is no refreshed row to tag");
        _editChild.Verify(
            h => h.HandleAsync(
                It.Is<EditCommentCommand>(c => c.OrderId == OrderId && c.RowVersion.SequenceEqual(IfMatchToken)),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_WithoutADecodedToken_Throws_AndTheHandlerNeverRuns()
    {
        var controller = CreateController();
        controller.ControllerContext.HttpContext.Items.Remove(SupportsIfMatchAttribute.TokenItemKey);

        var act = async () => await controller.UpdateAsync(OrderId, NewUpdateRequest(), TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<InvalidOperationException>(
            "only an action carrying [SupportsIfMatch] has a decoded token to state");
        _update.Verify(
            h => h.HandleAsync(
                It.IsAny<UpdateEntityCommand<Order, OrderUpdateRequest, OrderIdentifierType>>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    /// <summary>
    /// The controller over the mocked write handlers, with the If-Match token already decoded into the
    /// request items, as <see cref="SupportsIfMatchAttribute"/> leaves it before the action runs.
    /// </summary>
    /// <returns>The controller under test.</returns>
    private OrdersController CreateController()
    {
        var controller = new OrdersController(
            queryService: Mock.Of<IEntityQueryService<Order, OrderDTO, OrderIdentifierType>>(),
            getByIdHandler: Mock.Of<IQueryHandler<GetOrderByIdQuery, Result<OrderDTO>>>(),
            createHandler: Mock.Of<ICommandHandler<OrderCreateRequest, Result<OrderDTO>>>(),
            updateHandler: _update.Object,
            changeStatusHandler: _changeStatus.Object,
            deleteHandler: Mock.Of<ICommandHandler<DeleteOrderCommand, Result>>(),
            addCommentHandler: Mock.Of<ICommandHandler<AddCommentCommand, Result<OrderCommentDTO>>>(),
            editCommentHandler: _editChild.Object,
            removeCommentHandler: Mock.Of<ICommandHandler<RemoveCommentCommand, Result>>(),
            logger: NullLogger<OrdersController>.Instance);

        var httpContext = new DefaultHttpContext();
        httpContext.Items[SupportsIfMatchAttribute.TokenItemKey] = IfMatchToken;
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        return controller;
    }

    private static OrderUpdateRequest NewUpdateRequest() => new()
    {
        Title = "Printer offline",
        Description = "The third-floor printer drops off the network.",
    };

    private static OrderDTO NewOrderDTO(byte[] rowVersion) => new()
    {
        Id = OrderId,
        RowVersion = rowVersion,
        Title = "Printer offline",
        Description = "The third-floor printer drops off the network.",
        Status = OrderStatus.Open,
        RequesterUserId = 42,
    };
}
