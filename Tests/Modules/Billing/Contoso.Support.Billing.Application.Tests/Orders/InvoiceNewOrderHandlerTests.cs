using System.Linq.Expressions;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Application.Billing.IntegrationEventHandlers;
using Contoso.Support.Billing.Application.Billing.UseCases.Create;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;
using Contoso.Support.Orders.Shared.Orders.IntegrationEvents;
using Moq;

namespace Contoso.Support.Billing.Application.Tests.Orders;

/// <summary>
/// Billing's reaction to a new order: one invoice per order, none when the event is delivered again, and
/// an exception (never a silent success) when the invoice is refused, so the transport delivers it again.
/// </summary>
public sealed class InvoiceNewOrderHandlerTests
{
    private const int OrderId = 12;

    private const int RequesterUserId = 42;

    private readonly Mock<ICommandHandler<InvoiceCreateRequest, Result<InvoiceDTO>>> _create = new();

    private readonly Mock<IReadRepository<Invoice, InvoiceIdentifierType>> _invoices = new();

    [Fact]
    public async Task ANewOrder_OpensOneInvoice_ForTheSameRequester()
    {
        InvoiceCreateRequest? sent = null;
        _create.Setup(handler => handler.HandleAsync(It.IsAny<InvoiceCreateRequest>(), It.IsAny<CancellationToken>()))
            .Callback<InvoiceCreateRequest, CancellationToken>((request, _) => sent = request)
            .ReturnsAsync(Result.Success(new InvoiceDTO
            {
                Id = 3,
                Title = "Order 12",
                Description = "Opened automatically when the order was opened.",
                RequesterUserId = RequesterUserId,
                Status = InvoiceStatus.Open,
                RowVersion = [],
            }));

        await HandleAsync();

        sent.Should().NotBeNull();
        sent.Title.Should().Be("Order 12");
        sent.RequesterUserId.Should().Be(RequesterUserId);
    }

    [Fact]
    public async Task TheSameOrder_DeliveredAgain_OpensNoSecondInvoice()
    {
        _invoices
            .Setup(repository => repository.ExistsAsync(It.IsAny<Expression<Func<Invoice, bool>>>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        await HandleAsync();

        _create.Verify(handler => handler.HandleAsync(It.IsAny<InvoiceCreateRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ARefusedInvoice_Throws_SoTheEventIsDeliveredAgain()
    {
        _create.Setup(handler => handler.HandleAsync(It.IsAny<InvoiceCreateRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<InvoiceDTO>(Error.Validation("Invoice.Title.Empty", "The title is empty.")));

        var handling = HandleAsync;

        (await handling.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*Order 12*Invoice.Title.Empty*");
    }

    private async Task HandleAsync()
    {
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(work => work.GetReadRepository<Invoice, InvoiceIdentifierType>()).Returns(_invoices.Object);

        var services = new ServiceCollection();
        services.AddScoped(_ => unitOfWork.Object);
        services.AddScoped(_ => _create.Object);
        await using var provider = services.BuildServiceProvider();

        var handler = new InvoiceNewOrderHandler(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<InvoiceNewOrderHandler>.Instance);
        await handler.HandleAsync(new OrderOpenedIntegrationEvent(OrderId, RequesterUserId), TestContext.Current.CancellationToken);
    }
}
