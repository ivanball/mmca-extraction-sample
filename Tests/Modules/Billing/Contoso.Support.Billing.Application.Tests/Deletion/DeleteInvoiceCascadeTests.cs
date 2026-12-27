using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Application.Billing.UseCases.Create;
using Contoso.Support.Billing.Application.Billing.UseCases.Delete;
using Contoso.Support.Billing.Domain.Billing;
using Moq;

namespace Contoso.Support.Billing.Application.Tests.Deletion;

/// <summary>
/// Pins why <see cref="DeleteInvoiceHandler"/> stays hand-written instead of handing the delete verb
/// to the framework's generic handler: the soft delete has to reach the invoice's children, and
/// <c>Delete()</c> can only cascade over children that were loaded. A handler that fetched the invoice
/// alone, or untracked, would mark nothing beneath it (or nothing at all) and still answer success,
/// so nothing but these tests notices.
/// <para>
/// The handler is resolved from the module's own registration, which is the same resolution the
/// controller's injected delete handler goes through.
/// </para>
/// </summary>
public sealed class DeleteInvoiceCascadeTests
{
    private const InvoiceIdentifierType InvoiceId = 7;

    [Fact]
    public void DeleteCommand_ResolvesTo_TheHandWrittenHandler()
    {
        var handler = ResolveHandler(new Mock<IRepository<Invoice, InvoiceIdentifierType>>(), new Mock<IUnitOfWork>());

        handler.Should().BeOfType<DeleteInvoiceHandler>(
            "the generic delete handler AddEntityCrud also registers loads no children, so the cascade would silently stop");
    }

    [Fact]
    public async Task Delete_LoadsTheInvoiceTracked_AndSoftDeletesIt()
    {
        var invoice = await NewInvoiceAsync();
        var recorder = new LoadRecorder();
        var repository = InvoiceRepositoryReturning(invoice, recorder);
        var unitOfWork = UnitOfWorkOver(repository);

        var result = await ResolveHandler(repository, unitOfWork).HandleAsync(
            new DeleteInvoiceCommand(InvoiceId),
            TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        recorder.AsTracking.Should().BeTrue("a soft delete on an untracked entity is never written by SaveChanges");
        invoice.IsDeleted.Should().BeTrue();
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Delete_OfAMissingInvoice_ReportsNotFound_AndSavesNothing()
    {
        var repository = new Mock<IRepository<Invoice, InvoiceIdentifierType>>();
        var unitOfWork = UnitOfWorkOver(repository);

        var result = await ResolveHandler(repository, unitOfWork).HandleAsync(
            new DeleteInvoiceCommand(InvoiceId),
            TestContext.Current.CancellationToken);

        result.IsFailure.Should().BeTrue();
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Delete_EagerLoadsTheChildren_SoTheCascadeReachesThem()
    {
        var invoice = await NewInvoiceAsync();
        var child = invoice.AddComment(id: null, "Looking into it.", authorUserId: 7).Value!;
        var recorder = new LoadRecorder();
        var repository = InvoiceRepositoryReturning(invoice, recorder);

        var result = await ResolveHandler(repository, UnitOfWorkOver(repository)).HandleAsync(
            new DeleteInvoiceCommand(InvoiceId),
            TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        recorder.Includes.Should().Contain(
            nameof(Invoice.Comments),
            "without the eager load the children are never in memory, and Delete() cascades over an empty collection");
        child.IsDeleted.Should().BeTrue("the aggregate's Delete() soft-deletes every loaded child with it");
    }

    /// <summary>
    /// Builds the invoice through the module's own create mapper rather than the domain factory, so
    /// the shape flags reach a single object initializer instead of a positional argument list.
    /// </summary>
    /// <returns>A new, open invoice.</returns>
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

    private static Mock<IRepository<Invoice, InvoiceIdentifierType>> InvoiceRepositoryReturning(Invoice invoice, LoadRecorder recorder)
    {
        var repository = new Mock<IRepository<Invoice, InvoiceIdentifierType>>();
        repository
            .Setup(r => r.GetByIdAsync(
                InvoiceId,
                It.IsAny<IEnumerable<string>>(),
                It.IsAny<bool>(),
                It.IsAny<CancellationToken>()))
            .Callback<InvoiceIdentifierType, IEnumerable<string>, bool, CancellationToken>((_, includes, asTracking, _) =>
            {
                recorder.Includes = [.. includes];
                recorder.AsTracking = asTracking;
            })
            .ReturnsAsync(invoice);
        return repository;
    }

    private static Mock<IUnitOfWork> UnitOfWorkOver(Mock<IRepository<Invoice, InvoiceIdentifierType>> repository)
    {
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.GetRepository<Invoice, InvoiceIdentifierType>()).Returns(repository.Object);
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        return unitOfWork;
    }

    private static ICommandHandler<DeleteInvoiceCommand, Result> ResolveHandler(
        Mock<IRepository<Invoice, InvoiceIdentifierType>> repository,
        Mock<IUnitOfWork> unitOfWork)
    {
        unitOfWork.Setup(u => u.GetRepository<Invoice, InvoiceIdentifierType>()).Returns(repository.Object);

        var services = new ServiceCollection();
        services.AddSingleton(unitOfWork.Object);
        services.AddModuleBillingApplication();

        // Disposing the provider is safe here: the resolved handler already holds its dependencies.
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<ICommandHandler<DeleteInvoiceCommand, Result>>();
    }

    /// <summary>What the handler asked the repository for, read back by the assertions.</summary>
    private sealed class LoadRecorder
    {
        public IReadOnlyList<string> Includes { get; set; } = [];

        public bool AsTracking { get; set; }
    }
}
