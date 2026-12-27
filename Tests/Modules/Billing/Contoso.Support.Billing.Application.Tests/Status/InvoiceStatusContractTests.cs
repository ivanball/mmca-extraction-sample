using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using MMCA.Common.Application;
using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Shared.Abstractions;
using MMCA.Common.Shared.Identifiers;
using MMCA.Common.Shared.ValueObjects;
using Contoso.Support.Billing.Application.Billing.DTOs;
using Contoso.Support.Billing.Application.Billing.UseCases.ChangeStatus;
using Contoso.Support.Billing.Application.Billing.UseCases.Create;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;
using Moq;

namespace Contoso.Support.Billing.Application.Tests.Status;

/// <summary>
/// Pins the two conversion points between the aggregate's <see cref="InvoiceLifecycle"/> and the
/// wire enum <see cref="InvoiceStatus"/>: the DTO mapper on the way out and the status handler on the
/// way in. The contract stays the enum on purpose, so the API keeps sending and accepting NUMBERS:
/// were the DTO to carry the enumeration itself, the framework's enumeration converter (which
/// <c>AddAPI</c> registers) would turn every status into a string and refuse the numbers clients
/// send today.
/// </summary>
public sealed class InvoiceStatusContractTests
{
    private const InvoiceIdentifierType InvoiceId = 7;

    /// <summary>
    /// Web defaults plus the converter factories <c>AddAPI</c> registers
    /// (<c>MMCA.Common.API/DependencyInjection.cs</c>), which is what the API answers with.
    /// </summary>
    private static readonly JsonSerializerOptions AddApiOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new EnumerationJsonConverterFactory(), new StronglyTypedIdJsonConverterFactory() },
    };

    [Fact]
    public async Task Mapper_MapsEveryLifecycleToTheSameNamedEnum()
    {
        await using var provider = BuildModuleProvider();
        var mapper = provider.GetRequiredService<InvoiceDTOMapper>();

        foreach (var lifecycle in InvoiceLifecycle.All)
        {
            var invoice = await NewInvoiceAsync();
            invoice.ChangeStatus(lifecycle).IsSuccess.Should().BeTrue();

            var dto = mapper.MapToDTO(invoice);

            ((int)dto.Status).Should().Be(lifecycle.Value, "the wire number is the enumeration's value");
            Enum.GetName(dto.Status).Should().Be(lifecycle.Name, "the enum member and the enumeration member are the same status");
        }
    }

    [Fact]
    public async Task InvoiceDTO_SerializesStatusAsNumber_WithAddApiConverters()
    {
        await using var provider = BuildModuleProvider();
        var invoice = await NewInvoiceAsync();
        invoice.ChangeStatus(InvoiceLifecycle.Resolved).IsSuccess.Should().BeTrue();
        var dto = provider.GetRequiredService<InvoiceDTOMapper>().MapToDTO(invoice);

        string json = JsonSerializer.Serialize(dto, AddApiOptions);

        json.Should().Contain("\"status\":2", "the API's status stays the number it has always been");
        using var document = JsonDocument.Parse(json);
        document.RootElement.GetProperty("status").ValueKind.Should().Be(JsonValueKind.Number);
    }

    [Fact]
    public void ChangeInvoiceStatusRequest_DeserializesFromNumber()
    {
        const string json = """{"status":2}""";

        var request = JsonSerializer.Deserialize<ChangeInvoiceStatusRequest>(json, AddApiOptions);

        request.Should().NotBeNull();
        request.Status.Should().Be(InvoiceStatus.Resolved);
    }

    [Fact]
    public async Task Handler_ChangesAggregateStatusFromContract()
    {
        var invoice = await NewInvoiceAsync();
        var handler = ResolveHandler(InvoiceRepositoryReturning(invoice));

        var result = await handler.HandleAsync(
            new ChangeInvoiceStatusCommand(InvoiceId, InvoiceStatus.Resolved) { RowVersion = [1, 2, 3, 4] },
            TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        invoice.Status.Should().Be(InvoiceLifecycle.Resolved, "the handler resolves the wire enum into the aggregate's enumeration");
        result.Value!.Status.Should().Be(InvoiceStatus.Resolved, "and the refreshed DTO maps it back");
    }

    private static ServiceProvider BuildModuleProvider()
    {
        var services = new ServiceCollection();
        services.ScanModuleApplicationServices<ClassReference>();
        return services.BuildServiceProvider();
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

    private static ICommandHandler<ChangeInvoiceStatusCommand, Result<InvoiceDTO>> ResolveHandler(
        Mock<IRepository<Invoice, InvoiceIdentifierType>> repository)
    {
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.GetRepository<Invoice, InvoiceIdentifierType>()).Returns(repository.Object);
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var services = new ServiceCollection();
        services.AddSingleton(unitOfWork.Object);
        services.AddModuleBillingApplication();

        // Disposing the provider is safe here: the resolved handler already holds its dependencies.
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<ICommandHandler<ChangeInvoiceStatusCommand, Result<InvoiceDTO>>>();
    }
}
