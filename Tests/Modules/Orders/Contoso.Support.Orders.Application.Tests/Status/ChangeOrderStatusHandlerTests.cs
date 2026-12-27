using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.Application.Orders.UseCases.ChangeStatus;
using Contoso.Support.Orders.Application.Orders.UseCases.Create;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;
using Moq;

namespace Contoso.Support.Orders.Application.Tests.Status;

/// <summary>
/// What <see cref="ChangeOrderStatusHandler"/> saves and what it refuses. The conversion between the
/// wire enum and the aggregate's lifecycle is pinned by <see cref="OrderStatusContractTests"/>.
/// </summary>
public sealed class ChangeOrderStatusHandlerTests
{
    private const OrderIdentifierType OrderId = 7;

    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    [Fact]
    public async Task ChangeStatus_AppliesTheStatus_AndSavesOnce()
    {
        var order = await NewOrderAsync();

        var result = await ChangeStatusAsync(order, OrderStatus.InProgress);

        result.IsSuccess.Should().BeTrue();
        order.Status.Should().Be(OrderLifecycle.InProgress);
        VerifySaves(Times.Once());
    }

    [Fact]
    public async Task ChangeStatus_MovesAClosedOrderBackToOpen()
    {
        var order = await NewOrderAsync();
        order.ChangeStatus(OrderLifecycle.Closed).IsSuccess.Should().BeTrue();

        var result = await ChangeStatusAsync(order, OrderStatus.Open);

        result.IsSuccess.Should().BeTrue("a closed order takes no other activity, but its status can still be changed");
        order.Status.Should().Be(OrderLifecycle.Open);
        VerifySaves(Times.Once());
    }

    [Fact]
    public async Task ChangeStatus_ToAValueNoMemberCarries_FailsWithoutSaving()
    {
        var order = await NewOrderAsync();

        var result = await ChangeStatusAsync(order, (OrderStatus)99);

        result.IsFailure.Should().BeTrue();
        order.Status.Should().Be(OrderLifecycle.Open);
        VerifySaves(Times.Never());
    }

    [Fact]
    public async Task ChangeStatus_OfAMissingOrder_IsNotFound_WithoutSaving()
    {
        var result = await ChangeStatusAsync(order: null, OrderStatus.Closed);

        result.Errors.Should().ContainSingle().Which.Type.Should().Be(ErrorType.NotFound);
        VerifySaves(Times.Never());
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

    private void VerifySaves(Times times) =>
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), times);

    private async Task<Result<OrderDTO>> ChangeStatusAsync(Order? order, OrderStatus status)
    {
        var repository = new Mock<IRepository<Order, OrderIdentifierType>>();
        repository
            .Setup(r => r.GetByIdAsync(
                OrderId,
                It.IsAny<IEnumerable<string>>(),
                true,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);

        _unitOfWork.Setup(u => u.GetRepository<Order, OrderIdentifierType>()).Returns(repository.Object);
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var services = new ServiceCollection();
        services.AddSingleton(_unitOfWork.Object);
        services.AddModuleOrdersApplication();

        await using var provider = services.BuildServiceProvider();
        var handler = provider.GetRequiredService<ICommandHandler<ChangeOrderStatusCommand, Result<OrderDTO>>>();
        handler.Should().BeOfType<ChangeOrderStatusHandler>();

        return await handler.HandleAsync(
            new ChangeOrderStatusCommand(OrderId, status) { RowVersion = [1, 2, 3, 4] },
            TestContext.Current.CancellationToken);
    }
}
