using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.Application.Orders.UseCases.AddComment;
using Contoso.Support.Orders.Application.Orders.UseCases.Create;
using Contoso.Support.Orders.Application.Orders.UseCases.EditComment;
using Contoso.Support.Orders.Application.Orders.UseCases.RemoveComment;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;
using Moq;

namespace Contoso.Support.Orders.Application.Tests.Children;

/// <summary>
/// The three child use cases (<see cref="AddCommentHandler"/>, <see cref="EditCommentHandler"/>,
/// <see cref="RemoveCommentHandler"/>) end to end through the aggregate: each loads the order
/// tracked and with its children, lets the aggregate decide, and saves only when it agreed.
/// <para>
/// The repository double answers with the order only when the load names the child navigation, so a
/// handler that stopped eager-loading it fails here rather than reporting a wrong <c>NotFound</c> in
/// production. Handlers are resolved from the module's own registration, as the host resolves them.
/// </para>
/// </summary>
public sealed class CommentHandlerTests
{
    private const OrderIdentifierType OrderId = 7;

    private const int AuthorUserId = 9;

    private static readonly OrderCommentId UnknownCommentId = new(999);

    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    [Fact]
    public async Task Add_AppendsTheComment_SavesOnce_AndAnswersItsDto()
    {
        var order = await NewOrderAsync();
        var handler = ResolveHandler<ICommandHandler<AddCommentCommand, Result<OrderCommentDTO>>>(order);
        handler.Should().BeOfType<AddCommentHandler>();

        var result = await handler.HandleAsync(
            new AddCommentCommand(OrderId, "Looking into it.", AuthorUserId),
            TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Body.Should().Be("Looking into it.");
        result.Value.AuthorUserId.Should().Be(AuthorUserId);
        order.Comments.Should().ContainSingle().Which.Body.Should().Be("Looking into it.");
        VerifySaves(Times.Once());
    }

    [Fact]
    public async Task Add_WithAnInvalidBody_FailsWithoutSaving()
    {
        var order = await NewOrderAsync();
        var handler = ResolveHandler<ICommandHandler<AddCommentCommand, Result<OrderCommentDTO>>>(order);

        var result = await handler.HandleAsync(
            new AddCommentCommand(OrderId, string.Empty, AuthorUserId),
            TestContext.Current.CancellationToken);

        result.IsFailure.Should().BeTrue("the aggregate keeps the rule even when no validator ran first");
        order.Comments.Should().BeEmpty();
        VerifySaves(Times.Never());
    }

    [Fact]
    public async Task Edit_ReplacesTheBody_AndSavesOnce()
    {
        var order = await NewOrderAsync();
        var comment = AddComment(order);
        var handler = ResolveHandler<ICommandHandler<EditCommentCommand, Result>>(order);
        handler.Should().BeOfType<EditCommentHandler>();

        var result = await handler.HandleAsync(
            new EditCommentCommand(OrderId, comment.Id, "Fixed in the next build.") { RowVersion = [1, 2, 3, 4] },
            TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        comment.Body.Should().Be("Fixed in the next build.");
        VerifySaves(Times.Once());
    }

    [Fact]
    public async Task Edit_OfAnUnknownComment_IsNotFound_WithoutSaving()
    {
        var order = await NewOrderAsync();
        var comment = AddComment(order);
        var handler = ResolveHandler<ICommandHandler<EditCommentCommand, Result>>(order);

        var result = await handler.HandleAsync(
            new EditCommentCommand(OrderId, UnknownCommentId, "Fixed in the next build.") { RowVersion = [1, 2, 3, 4] },
            TestContext.Current.CancellationToken);

        result.Errors.Should().ContainSingle().Which.Type.Should().Be(ErrorType.NotFound);
        comment.Body.Should().Be("Looking into it.");
        VerifySaves(Times.Never());
    }

    [Fact]
    public async Task Remove_SoftDeletesTheComment_AndSavesOnce()
    {
        var order = await NewOrderAsync();
        var comment = AddComment(order);
        var handler = ResolveHandler<ICommandHandler<RemoveCommentCommand, Result>>(order);
        handler.Should().BeOfType<RemoveCommentHandler>();

        var result = await handler.HandleAsync(
            new RemoveCommentCommand(OrderId, comment.Id),
            TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        comment.IsDeleted.Should().BeTrue("a removal is a soft delete");
        VerifySaves(Times.Once());
    }

    [Fact]
    public async Task Remove_OfAnUnknownComment_IsNotFound_WithoutSaving()
    {
        var order = await NewOrderAsync();
        var comment = AddComment(order);
        var handler = ResolveHandler<ICommandHandler<RemoveCommentCommand, Result>>(order);

        var result = await handler.HandleAsync(
            new RemoveCommentCommand(OrderId, UnknownCommentId),
            TestContext.Current.CancellationToken);

        result.Errors.Should().ContainSingle().Which.Type.Should().Be(ErrorType.NotFound);
        comment.IsDeleted.Should().BeFalse();
        VerifySaves(Times.Never());
    }

    [Fact]
    public async Task EveryCommentCommand_OnAMissingOrder_IsNotFound_WithoutSaving()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var added = await ResolveHandler<ICommandHandler<AddCommentCommand, Result<OrderCommentDTO>>>(order: null)
            .HandleAsync(new AddCommentCommand(OrderId, "Looking into it.", AuthorUserId), cancellationToken);
        var edited = await ResolveHandler<ICommandHandler<EditCommentCommand, Result>>(order: null)
            .HandleAsync(
                new EditCommentCommand(OrderId, UnknownCommentId, "Fixed in the next build.") { RowVersion = [1, 2, 3, 4] },
                cancellationToken);
        var removed = await ResolveHandler<ICommandHandler<RemoveCommentCommand, Result>>(order: null)
            .HandleAsync(new RemoveCommentCommand(OrderId, UnknownCommentId), cancellationToken);

        added.Errors.Should().ContainSingle().Which.Type.Should().Be(ErrorType.NotFound);
        edited.Errors.Should().ContainSingle().Which.Type.Should().Be(ErrorType.NotFound);
        removed.Errors.Should().ContainSingle().Which.Type.Should().Be(ErrorType.NotFound);
        VerifySaves(Times.Never());
    }

    [Fact]
    public async Task EveryCommentCommand_OnAClosedOrder_IsRefused_WithoutSaving()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var order = await NewOrderAsync();
        var comment = AddComment(order);
        order.ChangeStatus(OrderLifecycle.Closed).IsSuccess.Should().BeTrue();

        var added = await ResolveHandler<ICommandHandler<AddCommentCommand, Result<OrderCommentDTO>>>(order)
            .HandleAsync(new AddCommentCommand(OrderId, "One more thing.", AuthorUserId), cancellationToken);
        var edited = await ResolveHandler<ICommandHandler<EditCommentCommand, Result>>(order)
            .HandleAsync(
                new EditCommentCommand(OrderId, comment.Id, "Fixed in the next build.") { RowVersion = [1, 2, 3, 4] },
                cancellationToken);
        var removed = await ResolveHandler<ICommandHandler<RemoveCommentCommand, Result>>(order)
            .HandleAsync(new RemoveCommentCommand(OrderId, comment.Id), cancellationToken);

        added.Errors.Should().ContainSingle().Which.Code.Should().Be("Order.Closed");
        edited.Errors.Should().ContainSingle().Which.Code.Should().Be("Order.Closed");
        removed.Errors.Should().ContainSingle().Which.Code.Should().Be("Order.Closed");
        order.Comments.Should().ContainSingle().Which.Body.Should().Be("Looking into it.");
        comment.IsDeleted.Should().BeFalse();
        VerifySaves(Times.Never());
    }

    private static OrderComment AddComment(Order order) =>
        order.AddComment(id: null, "Looking into it.", AuthorUserId).Value!;

    /// <summary>
    /// Builds the order through the module's own create mapper rather than the domain factory, so
    /// the shape flags reach a single object initializer instead of a positional argument list.
    /// </summary>
    /// <returns>A new order with no children.</returns>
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

    private THandler ResolveHandler<THandler>(Order? order)
        where THandler : notnull
    {
        var repository = new Mock<IRepository<Order, OrderIdentifierType>>();
        repository
            .Setup(r => r.GetByIdAsync(
                OrderId,
                It.Is<IEnumerable<string>>(includes => includes.Contains(nameof(Order.Comments))),
                true,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);

        _unitOfWork.Setup(u => u.GetRepository<Order, OrderIdentifierType>()).Returns(repository.Object);
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var services = new ServiceCollection();
        services.AddSingleton(_unitOfWork.Object);
        services.AddModuleOrdersApplication();

        // Disposing the provider is safe here: the resolved handler already holds its dependencies.
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<THandler>();
    }
}
