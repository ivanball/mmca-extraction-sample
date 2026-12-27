using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Application.Interfaces.Mapping;
using MMCA.Common.Application.Interfaces.Navigation;
using MMCA.Common.Application.Services.Navigation;
using MMCA.Common.Application.Services.Query;
using MMCA.Common.Domain.Interfaces;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;
using Moq;

namespace Contoso.Support.Billing.Application.Tests.Paging;

/// <summary>
/// Pins the module side of cursor paging (items 10 and 47): the invoice list pages through
/// <c>GET Billing/cursor?sortColumn=id&amp;sortDirection=desc</c>, newest first, so the query
/// service the module registers must accept that sort column and hand the page request to the
/// repository's keyset read. A column the response contract refuses comes back as a validation failure
/// and the repository is never called, which the invoice list would show as an empty, failed page.
/// <para>
/// The service is resolved through the module's real registration over a mocked unit of work, so no
/// database is involved.
/// </para>
/// </summary>
public sealed class InvoiceCursorPagingTests
{
    // The query service validates a client sort column against the response contract (InvoiceDTO),
    // which declares no CreatedOn, so the list sorts by id descending: ids are database-generated, so
    // the highest id is the newest invoice (support sweep ruling 2).
    private const string ListSortColumn = "id";

    [Fact]
    public async Task CursorPage_NewestFirst_ReachesTheRepository()
    {
        var repository = new Mock<IReadRepository<Invoice, InvoiceIdentifierType>>();
        repository
            .Setup(r => r.GetPageByCursorAsync(
                It.IsAny<KeysetPageRequest>(),
                It.IsAny<ISpecification<Invoice, InvoiceIdentifierType>?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success(new KeysetCollectionResult<Invoice>([], nextCursor: null)));
        await using var provider = BuildProvider(repository);
        var queryService = provider.GetRequiredService<IEntityQueryService<Invoice, InvoiceDTO, InvoiceIdentifierType>>();

        var page = await queryService.GetPageByCursorAsync(
            new KeysetPageRequest(pageSize: 20, sortColumn: ListSortColumn, descending: true, cursor: null),
            cancellationToken: TestContext.Current.CancellationToken);

        page.IsSuccess.Should().BeTrue(
            "the sort column the invoice list sends must be one the query service accepts: {0}",
            string.Join("; ", page.Errors.Select(error => error.Message)));
        repository.Verify(
            r => r.GetPageByCursorAsync(
                It.Is<KeysetPageRequest>(request => request.Descending && request.PageSize == 20),
                It.IsAny<ISpecification<Invoice, InvoiceIdentifierType>?>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    private static ServiceProvider BuildProvider(Mock<IReadRepository<Invoice, InvoiceIdentifierType>> repository)
    {
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.GetReadRepository<Invoice, InvoiceIdentifierType>()).Returns(repository.Object);

        var services = new ServiceCollection();
        services.AddSingleton(unitOfWork.Object);
        services.AddSingleton(Mock.Of<INavigationMetadataProvider>());
        services.AddSingleton(Mock.Of<IEntityQueryPipeline>());

        // The host's AddApplication supplies the populator: the open-generic null default the module
        // relies on, since it registers none of its own.
        services.AddScoped(typeof(INavigationPopulator<>), typeof(NullNavigationPopulator<>));
        services.AddModuleBillingApplication();
        return services.BuildServiceProvider();
    }
}
