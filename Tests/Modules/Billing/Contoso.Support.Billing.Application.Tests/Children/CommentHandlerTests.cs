using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Application.Billing.UseCases.AddComment;
using Contoso.Support.Billing.Application.Billing.UseCases.Create;
using Contoso.Support.Billing.Application.Billing.UseCases.EditComment;
using Contoso.Support.Billing.Application.Billing.UseCases.RemoveComment;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;
using Moq;

namespace Contoso.Support.Billing.Application.Tests.Children;

/// <summary>
/// The three child use cases (<see cref="AddCommentHandler"/>, <see cref="EditCommentHandler"/>,
/// <see cref="RemoveCommentHandler"/>) end to end through the aggregate: each loads the invoice
/// tracked and with its children, lets the aggregate decide, and saves only when it agreed.
/// <para>
/// The repository double answers with the invoice only when the load names the child navigation, so a
/// handler that stopped eager-loading it fails here rather than reporting a wrong <c>NotFound</c> in
/// production. Handlers are resolved from the module's own registration, as the host resolves them.
/// </para>
/// </summary>
public sealed class CommentHandlerTests
{
    private const InvoiceIdentifierType InvoiceId = 7;

    private const int AuthorUserId = 9;

    private static readonly InvoiceCommentId UnknownCommentId = new(999);

    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    [Fact]
    public async Task Add_AppendsTheComment_SavesOnce_AndAnswersItsDto()
    {
        var invoice = await NewInvoiceAsync();
        var handler = ResolveHandler<ICommandHandler<AddCommentCommand, Result<InvoiceCommentDTO>>>(invoice);
        handler.Should().BeOfType<AddCommentHandler>();

        var result = await handler.HandleAsync(
            new AddCommentCommand(InvoiceId, "Looking into it.", AuthorUserId),
            TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Body.Should().Be("Looking into it.");
        result.Value.AuthorUserId.Should().Be(AuthorUserId);
        invoice.Comments.Should().ContainSingle().Which.Body.Should().Be("Looking into it.");
        VerifySaves(Times.Once());
    }

    [Fact]
    public async Task Add_WithAnInvalidBody_FailsWithoutSaving()
    {
        var invoice = await NewInvoiceAsync();
        var handler = ResolveHandler<ICommandHandler<AddCommentCommand, Result<InvoiceCommentDTO>>>(invoice);

        var result = await handler.HandleAsync(
            new AddCommentCommand(InvoiceId, string.Empty, AuthorUserId),
            TestContext.Current.CancellationToken);

        result.IsFailure.Should().BeTrue("the aggregate keeps the rule even when no validator ran first");
        invoice.Comments.Should().BeEmpty();
        VerifySaves(Times.Never());
    }

    [Fact]
    public async Task Edit_ReplacesTheBody_AndSavesOnce()
    {
        var invoice = await NewInvoiceAsync();
        var comment = AddComment(invoice);
        var handler = ResolveHandler<ICommandHandler<EditCommentCommand, Result>>(invoice);
        handler.Should().BeOfType<EditCommentHandler>();

        var result = await handler.HandleAsync(
            new EditCommentCommand(InvoiceId, comment.Id, "Fixed in the next build.") { RowVersion = [1, 2, 3, 4] },
            TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        comment.Body.Should().Be("Fixed in the next build.");
        VerifySaves(Times.Once());
    }

    [Fact]
    public async Task Edit_OfAnUnknownComment_IsNotFound_WithoutSaving()
    {
        var invoice = await NewInvoiceAsync();
        var comment = AddComment(invoice);
        var handler = ResolveHandler<ICommandHandler<EditCommentCommand, Result>>(invoice);

        var result = await handler.HandleAsync(
            new EditCommentCommand(InvoiceId, UnknownCommentId, "Fixed in the next build.") { RowVersion = [1, 2, 3, 4] },
            TestContext.Current.CancellationToken);

        result.Errors.Should().ContainSingle().Which.Type.Should().Be(ErrorType.NotFound);
        comment.Body.Should().Be("Looking into it.");
        VerifySaves(Times.Never());
    }

    [Fact]
    public async Task Remove_SoftDeletesTheComment_AndSavesOnce()
    {
        var invoice = await NewInvoiceAsync();
        var comment = AddComment(invoice);
        var handler = ResolveHandler<ICommandHandler<RemoveCommentCommand, Result>>(invoice);
        handler.Should().BeOfType<RemoveCommentHandler>();

        var result = await handler.HandleAsync(
            new RemoveCommentCommand(InvoiceId, comment.Id),
            TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        comment.IsDeleted.Should().BeTrue("a removal is a soft delete");
        VerifySaves(Times.Once());
    }

    [Fact]
    public async Task Remove_OfAnUnknownComment_IsNotFound_WithoutSaving()
    {
        var invoice = await NewInvoiceAsync();
        var comment = AddComment(invoice);
        var handler = ResolveHandler<ICommandHandler<RemoveCommentCommand, Result>>(invoice);

        var result = await handler.HandleAsync(
            new RemoveCommentCommand(InvoiceId, UnknownCommentId),
            TestContext.Current.CancellationToken);

        result.Errors.Should().ContainSingle().Which.Type.Should().Be(ErrorType.NotFound);
        comment.IsDeleted.Should().BeFalse();
        VerifySaves(Times.Never());
    }

    [Fact]
    public async Task EveryCommentCommand_OnAMissingInvoice_IsNotFound_WithoutSaving()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var added = await ResolveHandler<ICommandHandler<AddCommentCommand, Result<InvoiceCommentDTO>>>(invoice: null)
            .HandleAsync(new AddCommentCommand(InvoiceId, "Looking into it.", AuthorUserId), cancellationToken);
        var edited = await ResolveHandler<ICommandHandler<EditCommentCommand, Result>>(invoice: null)
            .HandleAsync(
                new EditCommentCommand(InvoiceId, UnknownCommentId, "Fixed in the next build.") { RowVersion = [1, 2, 3, 4] },
                cancellationToken);
        var removed = await ResolveHandler<ICommandHandler<RemoveCommentCommand, Result>>(invoice: null)
            .HandleAsync(new RemoveCommentCommand(InvoiceId, UnknownCommentId), cancellationToken);

        added.Errors.Should().ContainSingle().Which.Type.Should().Be(ErrorType.NotFound);
        edited.Errors.Should().ContainSingle().Which.Type.Should().Be(ErrorType.NotFound);
        removed.Errors.Should().ContainSingle().Which.Type.Should().Be(ErrorType.NotFound);
        VerifySaves(Times.Never());
    }

    [Fact]
    public async Task EveryCommentCommand_OnAClosedInvoice_IsRefused_WithoutSaving()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var invoice = await NewInvoiceAsync();
        var comment = AddComment(invoice);
        invoice.ChangeStatus(InvoiceLifecycle.Closed).IsSuccess.Should().BeTrue();

        var added = await ResolveHandler<ICommandHandler<AddCommentCommand, Result<InvoiceCommentDTO>>>(invoice)
            .HandleAsync(new AddCommentCommand(InvoiceId, "One more thing.", AuthorUserId), cancellationToken);
        var edited = await ResolveHandler<ICommandHandler<EditCommentCommand, Result>>(invoice)
            .HandleAsync(
                new EditCommentCommand(InvoiceId, comment.Id, "Fixed in the next build.") { RowVersion = [1, 2, 3, 4] },
                cancellationToken);
        var removed = await ResolveHandler<ICommandHandler<RemoveCommentCommand, Result>>(invoice)
            .HandleAsync(new RemoveCommentCommand(InvoiceId, comment.Id), cancellationToken);

        added.Errors.Should().ContainSingle().Which.Code.Should().Be("Invoice.Closed");
        edited.Errors.Should().ContainSingle().Which.Code.Should().Be("Invoice.Closed");
        removed.Errors.Should().ContainSingle().Which.Code.Should().Be("Invoice.Closed");
        invoice.Comments.Should().ContainSingle().Which.Body.Should().Be("Looking into it.");
        comment.IsDeleted.Should().BeFalse();
        VerifySaves(Times.Never());
    }

    private static InvoiceComment AddComment(Invoice invoice) =>
        invoice.AddComment(id: null, "Looking into it.", AuthorUserId).Value!;

    /// <summary>
    /// Builds the invoice through the module's own create mapper rather than the domain factory, so
    /// the shape flags reach a single object initializer instead of a positional argument list.
    /// </summary>
    /// <returns>A new invoice with no children.</returns>
    private static async Task<Invoice> NewInvoiceAsync()
    {
        var created = await new InvoiceCreateRequestMapper().CreateEntityAsync(
            new InvoiceCreateRequest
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

    private THandler ResolveHandler<THandler>(Invoice? invoice)
        where THandler : notnull
    {
        var repository = new Mock<IRepository<Invoice, InvoiceIdentifierType>>();
        repository
            .Setup(r => r.GetByIdAsync(
                InvoiceId,
                It.Is<IEnumerable<string>>(includes => includes.Contains(nameof(Invoice.Comments))),
                true,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoice);

        _unitOfWork.Setup(u => u.GetRepository<Invoice, InvoiceIdentifierType>()).Returns(repository.Object);
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var services = new ServiceCollection();
        services.AddSingleton(_unitOfWork.Object);
        services.AddModuleBillingApplication();

        // Disposing the provider is safe here: the resolved handler already holds its dependencies.
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<THandler>();
    }
}
