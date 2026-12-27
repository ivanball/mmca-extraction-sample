using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using MMCA.Common.Shared.Abstractions;
using MMCA.Common.Shared.Auditing;
using MMCA.Common.UI.Services.Auditing;

namespace Contoso.Support.UI.Web.Components.Pages;

/// <summary>
/// The change history of one order, a read-only report: the framework's <c>AuditHistoryPanel</c>
/// over <see cref="IAuditHistoryUIService"/>, reading the application's one audit-history endpoint
/// (<c>GET Admin/AuditHistory/Order/{id}</c>, the module's <c>AuditHistoryController</c>) oldest
/// first, so the order's story reads from the change that created it down to the latest.
/// </summary>
public partial class OrderHistory
{
    // The endpoint's route and the name it knows the aggregate by: the controller's [Route] and the
    // aggregate's simple type name, which the endpoint matches in any case.
    private const string RoutePrefix = "Admin/AuditHistory";
    private const string EntityAlias = "Order";

    private const int PageSize = 20;

    /// <summary>Gets or sets the order whose history is shown.</summary>
    [Parameter] public int Id { get; set; }

    [Inject] private IAuditHistoryUIService AuditHistory { get; set; } = default!;

    [Inject] private IStringLocalizer<OrderHistory> L { get; set; } = default!;

    private string DetailUrl => string.Create(CultureInfo.InvariantCulture, $"/orders/{Id}");

    // The panel's page fetcher. The endpoint orders before it pages, so page 1 holds the EARLIEST
    // changes and every further page continues forward in time.
    private Task<Result<IReadOnlyList<AuditHistoryEntryDTO>>> FetchPageAsync(int page, int pageSize, CancellationToken cancellationToken) =>
        AuditHistory.GetPageAsync(
            RoutePrefix,
            EntityAlias,
            Id.ToString(CultureInfo.InvariantCulture),
            page,
            pageSize,
            AuditHistoryOrder.OldestFirst,
            cancellationToken);
}
