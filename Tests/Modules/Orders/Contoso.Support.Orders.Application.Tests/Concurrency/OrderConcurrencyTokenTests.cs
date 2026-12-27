using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Application.UseCases.Crud;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.Application.Orders.UseCases.ChangeStatus;
using Contoso.Support.Orders.Application.Orders.UseCases.EditComment;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;
using Moq;

namespace Contoso.Support.Orders.Application.Tests.Concurrency;

/// <summary>
/// ADR-035 round-trip: a write command carries the client's last-seen concurrency token (read from
/// the request's <c>If-Match</c> header), and the handler stamps it back as the tracked entity's
/// ORIGINAL <c>RowVersion</c> before saving. That single call is what turns a concurrent edit into a
/// 412 instead of a silent last-write-wins, and nothing at compile time requires a handler to make
/// it: dropping the line loses the protection with no build error, which is what these tests catch.
/// <para>
/// Handlers are resolved from the module's own convention scan rather than constructed by hand, so
/// the tests exercise the wiring the host actually uses and stay independent of handler
/// constructor shapes.
/// </para>
/// </summary>
public class OrderConcurrencyTokenTests
{
    private const OrderIdentifierType OrderId = 7;

    /// <summary>
    /// The update command is the framework's generic one, carrying the request whole. Built here so
    /// the shape flags reach a single object initializer rather than every call site.
    /// </summary>
    /// <param name="title">The new title.</param>
    /// <param name="rowVersion">The client's last-seen concurrency token.</param>
    /// <returns>An update command for <see cref="OrderId"/>.</returns>
    private static UpdateEntityCommand<Order, OrderUpdateRequest, OrderIdentifierType> UpdateCommand(
        string title,
        byte[] rowVersion) =>
        new(
            OrderId,
            new OrderUpdateRequest
            {
                Title = title,
                Description = "Returns a 500.",
            },
            rowVersion);

    [Fact]
    public async Task UpdateDetails_StampsTheClientToken_AsTheOriginalRowVersion()
    {
        byte[] clientToken = [1, 2, 3, 4];
        var order = NewOrder();
        var repository = OrderRepositoryReturning(order);

        var handler = ResolveHandler<ICommandHandler<UpdateEntityCommand<Order, OrderUpdateRequest, OrderIdentifierType>, Result<OrderDTO>>>(repository);
        var result = await handler.HandleAsync(UpdateCommand("Still cannot log in", clientToken));

        result.IsSuccess.Should().BeTrue();
        repository.Verify(r => r.SetOriginalRowVersion(order, clientToken), Times.Once);
    }

    [Fact]
    public async Task ChangeStatus_StampsTheClientToken_AsTheOriginalRowVersion()
    {
        byte[] clientToken = [5, 6, 7, 8];
        var order = NewOrder();
        var repository = OrderRepositoryReturning(order);

        var handler = ResolveHandler<ICommandHandler<ChangeOrderStatusCommand, Result<OrderDTO>>>(repository);
        var result = await handler.HandleAsync(
            new ChangeOrderStatusCommand(OrderId, OrderStatus.Closed) { RowVersion = clientToken });

        result.IsSuccess.Should().BeTrue();
        repository.Verify(r => r.SetOriginalRowVersion(order, clientToken), Times.Once);
    }

    [Fact]
    public async Task EditComment_StampsTheClientToken_OnTheAggregateRoot()
    {
        byte[] clientToken = [9, 10, 11, 12];
        var order = NewOrder();
        var comment = order.AddComment(id: null, "Looking into it.", authorUserId: 7).Value!;
        var repository = OrderRepositoryReturning(order);

        var handler = ResolveHandler<ICommandHandler<EditCommentCommand, Result>>(repository);
        var result = await handler.HandleAsync(
            new EditCommentCommand(OrderId, comment.Id, "Still looking into it.") { RowVersion = clientToken });

        result.IsSuccess.Should().BeTrue();
        repository.Verify(
            r => r.SetOriginalRowVersion(order, clientToken),
            Times.Once,
            "the token a child edit is conditioned on is the owning aggregate's, which is what the order read's ETag carries");
    }

    private static Order NewOrder() =>
        Order.Create(id: null, "Cannot log in", "The login page returns a 500.", requesterUserId: 42).Value!;

    private static Mock<IRepository<Order, OrderIdentifierType>> OrderRepositoryReturning(Order order)
    {
        var repository = new Mock<IRepository<Order, OrderIdentifierType>>();
        repository
            .Setup(r => r.GetByIdAsync(
                OrderId,
                It.IsAny<IEnumerable<string>>(),
                true,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        return repository;
    }

    private static THandler ResolveHandler<THandler>(Mock<IRepository<Order, OrderIdentifierType>> repository)
        where THandler : notnull
    {
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.GetRepository<Order, OrderIdentifierType>()).Returns(repository.Object);
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        // The module's own registration rather than the bare scan: the update verb is registered by
        // AddEntityCrud (or, where the aggregate needs an eager load, by the module's subclass that
        // the scan appends, which wins), and only AddModuleOrdersApplication runs both.
        var services = new ServiceCollection();
        services.AddSingleton(unitOfWork.Object);
        services.AddModuleOrdersApplication();

        // Disposing the provider is safe here: the resolved handler already holds its dependencies.
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<THandler>();
    }
}
