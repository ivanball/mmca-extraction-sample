using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.Application.Orders.UseCases.Create;
using Contoso.Support.Orders.Application.Orders.UseCases.Delete;
using Contoso.Support.Orders.Domain.Orders;
using Moq;

namespace Contoso.Support.Orders.Application.Tests.Deletion;

/// <summary>
/// Pins why <see cref="DeleteOrderHandler"/> stays hand-written instead of handing the delete verb
/// to the framework's generic handler: the soft delete has to reach the order's children, and
/// <c>Delete()</c> can only cascade over children that were loaded. A handler that fetched the order
/// alone, or untracked, would mark nothing beneath it (or nothing at all) and still answer success,
/// so nothing but these tests notices.
/// <para>
/// The handler is resolved from the module's own registration, which is the same resolution the
/// controller's injected delete handler goes through.
/// </para>
/// </summary>
public sealed class DeleteOrderCascadeTests
{
    private const OrderIdentifierType OrderId = 7;

    [Fact]
    public void DeleteCommand_ResolvesTo_TheHandWrittenHandler()
    {
        var handler = ResolveHandler(new Mock<IRepository<Order, OrderIdentifierType>>(), new Mock<IUnitOfWork>());

        handler.Should().BeOfType<DeleteOrderHandler>(
            "the generic delete handler AddEntityCrud also registers loads no children, so the cascade would silently stop");
    }

    [Fact]
    public async Task Delete_LoadsTheOrderTracked_AndSoftDeletesIt()
    {
        var order = await NewOrderAsync();
        var recorder = new LoadRecorder();
        var repository = OrderRepositoryReturning(order, recorder);
        var unitOfWork = UnitOfWorkOver(repository);

        var result = await ResolveHandler(repository, unitOfWork).HandleAsync(
            new DeleteOrderCommand(OrderId),
            TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        recorder.AsTracking.Should().BeTrue("a soft delete on an untracked entity is never written by SaveChanges");
        order.IsDeleted.Should().BeTrue();
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Delete_OfAMissingOrder_ReportsNotFound_AndSavesNothing()
    {
        var repository = new Mock<IRepository<Order, OrderIdentifierType>>();
        var unitOfWork = UnitOfWorkOver(repository);

        var result = await ResolveHandler(repository, unitOfWork).HandleAsync(
            new DeleteOrderCommand(OrderId),
            TestContext.Current.CancellationToken);

        result.IsFailure.Should().BeTrue();
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Delete_EagerLoadsTheChildren_SoTheCascadeReachesThem()
    {
        var order = await NewOrderAsync();
        var child = order.AddComment(id: null, "Looking into it.", authorUserId: 7).Value!;
        var recorder = new LoadRecorder();
        var repository = OrderRepositoryReturning(order, recorder);

        var result = await ResolveHandler(repository, UnitOfWorkOver(repository)).HandleAsync(
            new DeleteOrderCommand(OrderId),
            TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        recorder.Includes.Should().Contain(
            nameof(Order.Comments),
            "without the eager load the children are never in memory, and Delete() cascades over an empty collection");
        child.IsDeleted.Should().BeTrue("the aggregate's Delete() soft-deletes every loaded child with it");
    }

    /// <summary>
    /// Builds the order through the module's own create mapper rather than the domain factory, so
    /// the shape flags reach a single object initializer instead of a positional argument list.
    /// </summary>
    /// <returns>A new, open order.</returns>
    private static async Task<Order> NewOrderAsync()
    {
        var created = await new OrderCreateRequestMapper().CreateEntityAsync(
            new OrderCreateRequest
            {
                Title = "Cannot log in",
                Description = "The login page returns a 500.",
                RequesterUserId = 42,
            },
            TestContext.Current.CancellationToken);

        return created.Value!;
    }

    private static Mock<IRepository<Order, OrderIdentifierType>> OrderRepositoryReturning(Order order, LoadRecorder recorder)
    {
        var repository = new Mock<IRepository<Order, OrderIdentifierType>>();
        repository
            .Setup(r => r.GetByIdAsync(
                OrderId,
                It.IsAny<IEnumerable<string>>(),
                It.IsAny<bool>(),
                It.IsAny<CancellationToken>()))
            .Callback<OrderIdentifierType, IEnumerable<string>, bool, CancellationToken>((_, includes, asTracking, _) =>
            {
                recorder.Includes = [.. includes];
                recorder.AsTracking = asTracking;
            })
            .ReturnsAsync(order);
        return repository;
    }

    private static Mock<IUnitOfWork> UnitOfWorkOver(Mock<IRepository<Order, OrderIdentifierType>> repository)
    {
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.GetRepository<Order, OrderIdentifierType>()).Returns(repository.Object);
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        return unitOfWork;
    }

    private static ICommandHandler<DeleteOrderCommand, Result> ResolveHandler(
        Mock<IRepository<Order, OrderIdentifierType>> repository,
        Mock<IUnitOfWork> unitOfWork)
    {
        unitOfWork.Setup(u => u.GetRepository<Order, OrderIdentifierType>()).Returns(repository.Object);

        var services = new ServiceCollection();
        services.AddSingleton(unitOfWork.Object);
        services.AddModuleOrdersApplication();

        // Disposing the provider is safe here: the resolved handler already holds its dependencies.
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<ICommandHandler<DeleteOrderCommand, Result>>();
    }

    /// <summary>What the handler asked the repository for, read back by the assertions.</summary>
    private sealed class LoadRecorder
    {
        public IReadOnlyList<string> Includes { get; set; } = [];

        public bool AsTracking { get; set; }
    }
}
