using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using MMCA.Common.Application;
using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Shared.Abstractions;
using MMCA.Common.Shared.Identifiers;
using MMCA.Common.Shared.ValueObjects;
using Contoso.Support.Orders.Application.Orders.DTOs;
using Contoso.Support.Orders.Application.Orders.UseCases.ChangeStatus;
using Contoso.Support.Orders.Application.Orders.UseCases.Create;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;
using Moq;

namespace Contoso.Support.Orders.Application.Tests.Status;

/// <summary>
/// Pins the two conversion points between the aggregate's <see cref="OrderLifecycle"/> and the
/// wire enum <see cref="OrderStatus"/>: the DTO mapper on the way out and the status handler on the
/// way in. The contract stays the enum on purpose, so the API keeps sending and accepting NUMBERS:
/// were the DTO to carry the enumeration itself, the framework's enumeration converter (which
/// <c>AddAPI</c> registers) would turn every status into a string and refuse the numbers clients
/// send today.
/// </summary>
public sealed class OrderStatusContractTests
{
    private const OrderIdentifierType OrderId = 7;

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
        var mapper = provider.GetRequiredService<OrderDTOMapper>();

        foreach (var lifecycle in OrderLifecycle.All)
        {
            var order = await NewOrderAsync();
            order.ChangeStatus(lifecycle).IsSuccess.Should().BeTrue();

            var dto = mapper.MapToDTO(order);

            ((int)dto.Status).Should().Be(lifecycle.Value, "the wire number is the enumeration's value");
            Enum.GetName(dto.Status).Should().Be(lifecycle.Name, "the enum member and the enumeration member are the same status");
        }
    }

    [Fact]
    public async Task OrderDTO_SerializesStatusAsNumber_WithAddApiConverters()
    {
        await using var provider = BuildModuleProvider();
        var order = await NewOrderAsync();
        order.ChangeStatus(OrderLifecycle.Resolved).IsSuccess.Should().BeTrue();
        var dto = provider.GetRequiredService<OrderDTOMapper>().MapToDTO(order);

        string json = JsonSerializer.Serialize(dto, AddApiOptions);

        json.Should().Contain("\"status\":2", "the API's status stays the number it has always been");
        using var document = JsonDocument.Parse(json);
        document.RootElement.GetProperty("status").ValueKind.Should().Be(JsonValueKind.Number);
    }

    [Fact]
    public void ChangeOrderStatusRequest_DeserializesFromNumber()
    {
        const string json = """{"status":2}""";

        var request = JsonSerializer.Deserialize<ChangeOrderStatusRequest>(json, AddApiOptions);

        request.Should().NotBeNull();
        request.Status.Should().Be(OrderStatus.Resolved);
    }

    [Fact]
    public async Task Handler_ChangesAggregateStatusFromContract()
    {
        var order = await NewOrderAsync();
        var handler = ResolveHandler(OrderRepositoryReturning(order));

        var result = await handler.HandleAsync(
            new ChangeOrderStatusCommand(OrderId, OrderStatus.Resolved) { RowVersion = [1, 2, 3, 4] },
            TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        order.Status.Should().Be(OrderLifecycle.Resolved, "the handler resolves the wire enum into the aggregate's enumeration");
        result.Value!.Status.Should().Be(OrderStatus.Resolved, "and the refreshed DTO maps it back");
    }

    private static ServiceProvider BuildModuleProvider()
    {
        var services = new ServiceCollection();
        services.ScanModuleApplicationServices<ClassReference>();
        return services.BuildServiceProvider();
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

    private static ICommandHandler<ChangeOrderStatusCommand, Result<OrderDTO>> ResolveHandler(
        Mock<IRepository<Order, OrderIdentifierType>> repository)
    {
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.GetRepository<Order, OrderIdentifierType>()).Returns(repository.Object);
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var services = new ServiceCollection();
        services.AddSingleton(unitOfWork.Object);
        services.AddModuleOrdersApplication();

        // Disposing the provider is safe here: the resolved handler already holds its dependencies.
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<ICommandHandler<ChangeOrderStatusCommand, Result<OrderDTO>>>();
    }
}
