using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using MMCA.Common.API.Controllers;
using MMCA.Common.Application.Interfaces.Mapping;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Orders.API.Controllers;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;
using Moq;

namespace Contoso.Support.Architecture.Tests;

/// <summary>
/// Pins the CSV export decision on <see cref="OrdersController"/>. The framework's export is
/// fail-closed (a null read specification answers 403 <c>Export.RowScopeRequired</c>), and this
/// controller opts in to the whole-table export deliberately: the orders are the shared queue every
/// caller of the controller already lists, and tenancy is applied by the EF query filter rather than
/// by a specification. Losing the opt-in would turn the export into a 403 for every caller.
/// </summary>
public sealed class OrdersExportScopeTests
{
    [Fact]
    public async Task ExportAsync_OptedInToUnscopedExport_StreamsTheListInsteadOfRefusing()
    {
        var queryService = new Mock<IEntityQueryService<Order, OrderDTO, OrderIdentifierType>>();
        queryService
            .Setup(q => q.GetAllAsync(It.IsAny<EntityListRequest<Order, OrderIdentifierType>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success(new PagedCollectionResult<object>([], new PaginationMetadata(0, 1, 1))));

        await using var body = new MemoryStream();
        OrdersController sut = CreateController(queryService.Object, body);

        IActionResult result = await sut.ExportAsync(cancellationToken: TestContext.Current.CancellationToken);

        result.Should().BeOfType<EmptyResult>(because: "an opted-in export streams the CSV rather than answering 403 Export.RowScopeRequired");
        sut.Response.ContentType.Should().Be(EntityControllerBase<Order, OrderDTO, OrderIdentifierType>.CsvContentType);
        body.Length.Should().BePositive(because: "the header row is written even when the queue is empty");
        queryService.Verify(
            q => q.GetAllAsync(
                It.Is<EntityListRequest<Order, OrderIdentifierType>>(request => request.Specification == null),
                It.IsAny<CancellationToken>()),
            Times.Once,
            "the export queries exactly what the unscoped list endpoint does");
    }

    /// <summary>
    /// Builds the controller with a loose mock for every handler. The constructor's handler list
    /// varies with the template's optional module axes, so it is filled by reflection rather than
    /// named argument by argument.
    /// </summary>
    private static OrdersController CreateController(
        IEntityQueryService<Order, OrderDTO, OrderIdentifierType> queryService,
        Stream body)
    {
        ConstructorInfo constructor = typeof(OrdersController).GetConstructors().Single();
        object?[] arguments = [.. constructor.GetParameters().Select(p => p.ParameterType.IsInstanceOfType(queryService)
            ? queryService
            : ((Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(p.ParameterType))!).Object)];

        var controller = (OrdersController)constructor.Invoke(arguments);
        var httpContext = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() };
        httpContext.Response.Body = body;
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        return controller;
    }
}
