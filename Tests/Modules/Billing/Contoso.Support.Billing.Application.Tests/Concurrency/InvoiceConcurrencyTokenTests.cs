using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Application.UseCases.Crud;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Application.Billing.UseCases.ChangeStatus;
using Contoso.Support.Billing.Application.Billing.UseCases.EditComment;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;
using Moq;

namespace Contoso.Support.Billing.Application.Tests.Concurrency;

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
public class InvoiceConcurrencyTokenTests
{
    private const InvoiceIdentifierType InvoiceId = 7;

    /// <summary>
    /// The update command is the framework's generic one, carrying the request whole. Built here so
    /// the shape flags reach a single object initializer rather than every call site.
    /// </summary>
    /// <param name="title">The new title.</param>
    /// <param name="rowVersion">The client's last-seen concurrency token.</param>
    /// <returns>An update command for <see cref="InvoiceId"/>.</returns>
    private static UpdateEntityCommand<Invoice, InvoiceUpdateRequest, InvoiceIdentifierType> UpdateCommand(
        string title,
        byte[] rowVersion) =>
        new(
            InvoiceId,
            new InvoiceUpdateRequest
            {
                Title = title,
                Description = "Returns a 500.",
            },
            rowVersion);

    [Fact]
    public async Task UpdateDetails_StampsTheClientToken_AsTheOriginalRowVersion()
    {
        byte[] clientToken = [1, 2, 3, 4];
        var invoice = NewInvoice();
        var repository = InvoiceRepositoryReturning(invoice);

        var handler = ResolveHandler<ICommandHandler<UpdateEntityCommand<Invoice, InvoiceUpdateRequest, InvoiceIdentifierType>, Result<InvoiceDTO>>>(repository);
        var result = await handler.HandleAsync(UpdateCommand("Still cannot log in", clientToken));

        result.IsSuccess.Should().BeTrue();
        repository.Verify(r => r.SetOriginalRowVersion(invoice, clientToken), Times.Once);
    }

    [Fact]
    public async Task ChangeStatus_StampsTheClientToken_AsTheOriginalRowVersion()
    {
        byte[] clientToken = [5, 6, 7, 8];
        var invoice = NewInvoice();
        var repository = InvoiceRepositoryReturning(invoice);

        var handler = ResolveHandler<ICommandHandler<ChangeInvoiceStatusCommand, Result<InvoiceDTO>>>(repository);
        var result = await handler.HandleAsync(
            new ChangeInvoiceStatusCommand(InvoiceId, InvoiceStatus.Closed) { RowVersion = clientToken });

        result.IsSuccess.Should().BeTrue();
        repository.Verify(r => r.SetOriginalRowVersion(invoice, clientToken), Times.Once);
    }

    [Fact]
    public async Task EditComment_StampsTheClientToken_OnTheAggregateRoot()
    {
        byte[] clientToken = [9, 10, 11, 12];
        var invoice = NewInvoice();
        var comment = invoice.AddComment(id: null, "Looking into it.", authorUserId: 7).Value!;
        var repository = InvoiceRepositoryReturning(invoice);

        var handler = ResolveHandler<ICommandHandler<EditCommentCommand, Result>>(repository);
        var result = await handler.HandleAsync(
            new EditCommentCommand(InvoiceId, comment.Id, "Still looking into it.") { RowVersion = clientToken });

        result.IsSuccess.Should().BeTrue();
        repository.Verify(
            r => r.SetOriginalRowVersion(invoice, clientToken),
            Times.Once,
            "the token a child edit is conditioned on is the owning aggregate's, which is what the invoice read's ETag carries");
    }

    private static Invoice NewInvoice() =>
        Invoice.Create(id: null, "Cannot log in", "The login page returns a 500.", requesterUserId: 42).Value!;

    private static Mock<IRepository<Invoice, InvoiceIdentifierType>> InvoiceRepositoryReturning(Invoice invoice)
    {
        var repository = new Mock<IRepository<Invoice, InvoiceIdentifierType>>();
        repository
            .Setup(r => r.GetByIdAsync(
                InvoiceId,
                It.IsAny<IEnumerable<string>>(),
                true,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoice);
        return repository;
    }

    private static THandler ResolveHandler<THandler>(Mock<IRepository<Invoice, InvoiceIdentifierType>> repository)
        where THandler : notnull
    {
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.GetRepository<Invoice, InvoiceIdentifierType>()).Returns(repository.Object);
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        // The module's own registration rather than the bare scan: the update verb is registered by
        // AddEntityCrud (or, where the aggregate needs an eager load, by the module's subclass that
        // the scan appends, which wins), and only AddModuleBillingApplication runs both.
        var services = new ServiceCollection();
        services.AddSingleton(unitOfWork.Object);
        services.AddModuleBillingApplication();

        // Disposing the provider is safe here: the resolved handler already holds its dependencies.
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<THandler>();
    }
}
