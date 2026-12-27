using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Application.Billing.UseCases.ChangeStatus;
using Contoso.Support.Billing.Application.Billing.UseCases.Create;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;
using Moq;

namespace Contoso.Support.Billing.Application.Tests.Status;

/// <summary>
/// What <see cref="ChangeInvoiceStatusHandler"/> saves and what it refuses. The conversion between the
/// wire enum and the aggregate's lifecycle is pinned by <see cref="InvoiceStatusContractTests"/>.
/// </summary>
public sealed class ChangeInvoiceStatusHandlerTests
{
    private const InvoiceIdentifierType InvoiceId = 7;

    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    [Fact]
    public async Task ChangeStatus_AppliesTheStatus_AndSavesOnce()
    {
        var invoice = await NewInvoiceAsync();

        var result = await ChangeStatusAsync(invoice, InvoiceStatus.InProgress);

        result.IsSuccess.Should().BeTrue();
        invoice.Status.Should().Be(InvoiceLifecycle.InProgress);
        VerifySaves(Times.Once());
    }

    [Fact]
    public async Task ChangeStatus_MovesAClosedInvoiceBackToOpen()
    {
        var invoice = await NewInvoiceAsync();
        invoice.ChangeStatus(InvoiceLifecycle.Closed).IsSuccess.Should().BeTrue();

        var result = await ChangeStatusAsync(invoice, InvoiceStatus.Open);

        result.IsSuccess.Should().BeTrue("a closed invoice takes no other activity, but its status can still be changed");
        invoice.Status.Should().Be(InvoiceLifecycle.Open);
        VerifySaves(Times.Once());
    }

    [Fact]
    public async Task ChangeStatus_ToAValueNoMemberCarries_FailsWithoutSaving()
    {
        var invoice = await NewInvoiceAsync();

        var result = await ChangeStatusAsync(invoice, (InvoiceStatus)99);

        result.IsFailure.Should().BeTrue();
        invoice.Status.Should().Be(InvoiceLifecycle.Open);
        VerifySaves(Times.Never());
    }

    [Fact]
    public async Task ChangeStatus_OfAMissingInvoice_IsNotFound_WithoutSaving()
    {
        var result = await ChangeStatusAsync(invoice: null, InvoiceStatus.Closed);

        result.Errors.Should().ContainSingle().Which.Type.Should().Be(ErrorType.NotFound);
        VerifySaves(Times.Never());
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

    private void VerifySaves(Times times) =>
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), times);

    private async Task<Result<InvoiceDTO>> ChangeStatusAsync(Invoice? invoice, InvoiceStatus status)
    {
        var repository = new Mock<IRepository<Invoice, InvoiceIdentifierType>>();
        repository
            .Setup(r => r.GetByIdAsync(
                InvoiceId,
                It.IsAny<IEnumerable<string>>(),
                true,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoice);

        _unitOfWork.Setup(u => u.GetRepository<Invoice, InvoiceIdentifierType>()).Returns(repository.Object);
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var services = new ServiceCollection();
        services.AddSingleton(_unitOfWork.Object);
        services.AddModuleBillingApplication();

        await using var provider = services.BuildServiceProvider();
        var handler = provider.GetRequiredService<ICommandHandler<ChangeInvoiceStatusCommand, Result<InvoiceDTO>>>();
        handler.Should().BeOfType<ChangeInvoiceStatusHandler>();

        return await handler.HandleAsync(
            new ChangeInvoiceStatusCommand(InvoiceId, status) { RowVersion = [1, 2, 3, 4] },
            TestContext.Current.CancellationToken);
    }
}
