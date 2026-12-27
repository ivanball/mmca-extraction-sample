using System.Globalization;
using AngleSharp.Dom;
using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using MMCA.Common.Shared.Abstractions;
using MMCA.Common.Shared.Auditing;
using MMCA.Common.Testing.UI;
using MMCA.Common.UI.Resources;
using MMCA.Common.UI.Services.Auditing;
using Contoso.Support.UI.Web.Components.Pages;
using Xunit;

namespace Contoso.Support.UI.Web.Tests.Pages;

/// <summary>
/// The order history report. It must ask the framework's audit history service for THIS order,
/// through the route the seed mounts (<c>Admin/AuditHistory</c>, entity <c>Order</c>), oldest
/// first, and show what comes back in that order: "System" for a change no user made, and the empty
/// state when there is nothing to show.
/// </summary>
public sealed class OrderHistoryPageTests : BunitComponentTestBase
{
    private const int OrderId = 5;

    private static readonly DateTime Instant = new(2026, 11, 2, 9, 0, 0, DateTimeKind.Utc);

    private readonly RecordingAuditHistory _history = new();

    public OrderHistoryPageTests()
    {
        Services.AddSingleton<IAuditHistoryUIService>(_history);

        // After every Services.Add call: SetRendererInfo freezes the service provider.
        SetRendererInfo(new RendererInfo("Server", isInteractive: true));
    }

    private IStringLocalizer<SharedResource> Shared => Services.GetRequiredService<IStringLocalizer<SharedResource>>();

    [Fact]
    public void AsksTheAuditHistoryServiceForThisOrder_ThroughTheMountedRoute_OldestFirst()
    {
        _history.Serve = (_, _) => [Entry(1, "created")];

        var cut = RenderUnderTest<OrderHistory>(parameters => parameters.Add(page => page.Id, OrderId));

        cut.WaitForAssertion(() => _history.Calls.Should().ContainSingle());
        var call = _history.Calls[0];
        call.RoutePrefix.Should().Be("Admin/AuditHistory");
        call.EntityAlias.Should().Be("Order");
        call.EntityKey.Should().Be(OrderId.ToString(CultureInfo.InvariantCulture));
        call.Order.Should().Be(AuditHistoryOrder.OldestFirst);
        call.Page.Should().Be(1);
        call.PageSize.Should().BePositive();
    }

    [Fact]
    public void LoadMore_AsksForTheNextPage_WithTheSamePageSizeAndOrder()
    {
        // A full first page is what makes the panel offer the next one.
        _history.Serve = (page, pageSize) => page == 1
            ? [.. Enumerable.Range(1, pageSize).Select(i => Entry(i, "v" + i.ToString(CultureInfo.InvariantCulture)))]
            : [Entry(1000, "last")];
        var cut = RenderUnderTest<OrderHistory>(parameters => parameters.Add(page => page.Id, OrderId));
        cut.WaitForAssertion(() => LoadMoreButton(cut).Should().NotBeNull());

        LoadMoreButton(cut)!.Click();

        cut.WaitForAssertion(() => _history.Calls.Should().HaveCount(2));
        var first = _history.Calls[0];
        var second = _history.Calls[1];
        second.Page.Should().Be(2);
        second.PageSize.Should().Be(first.PageSize);
        second.Order.Should().Be(AuditHistoryOrder.OldestFirst);
        second.EntityKey.Should().Be(first.EntityKey);
        cut.WaitForAssertion(() => Rows(cut).Should().HaveCount(first.PageSize + 1));
        Cells(Rows(cut)[^1])[4].Should().Be("last");
    }

    [Fact]
    public void RendersTheEntries_InTheOrderReturned()
    {
        // The instants run backwards on purpose: the page must not re-sort what the endpoint ordered.
        _history.Serve = (_, _) =>
        [
            Entry(30, "first"),
            Entry(10, "second"),
            Entry(20, "third"),
        ];

        var cut = RenderUnderTest<OrderHistory>(parameters => parameters.Add(page => page.Id, OrderId));

        cut.WaitForAssertion(() => Rows(cut).Should().HaveCount(3));
        Rows(cut).Select(row => Cells(row)[4]).Should().Equal("first", "second", "third");
    }

    [Fact]
    public void EntryWithNoUser_ShowsSystem()
    {
        _history.Serve = (_, _) =>
        [
            Entry(1, "by the system", changedBy: null),
            Entry(2, "by a user", changedBy: 42),
        ];

        var cut = RenderUnderTest<OrderHistory>(parameters => parameters.Add(page => page.Id, OrderId));

        cut.WaitForAssertion(() => Rows(cut).Should().HaveCount(2));
        Rows(cut).Select(row => Cells(row)[1]).Should().Equal(Shared["AuditHistory.System"].Value, "42");
    }

    [Fact]
    public void NoHistory_ShowsTheEmptyState()
    {
        _history.Serve = (_, _) => [];

        var cut = RenderUnderTest<OrderHistory>(parameters => parameters.Add(page => page.Id, OrderId));

        cut.WaitForAssertion(() => cut.Markup.Should().Contain(Shared["AuditHistory.Empty"].Value));
        Rows(cut).Should().BeEmpty();
    }

    [Fact]
    public void SpanishResources_HoldTheSameKeys_AsTheEnglishOnes()
    {
        var english = KeysIn(string.Empty);

        english.Should().NotBeEmpty("an empty English set would make the comparison vacuous");
        KeysIn("es").Should().Equal(english);
    }

    private List<string> KeysIn(string culture)
    {
        var localizer = Services.GetRequiredService<IStringLocalizer<OrderHistory>>();
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            return [.. localizer.GetAllStrings(includeParentCultures: false).Select(s => s.Name).Order(StringComparer.Ordinal)];
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    private static AuditHistoryEntryDTO Entry(int minutes, string oldValue, int? changedBy = 1) => new()
    {
        Id = Guid.NewGuid(),
        EntityType = "Contoso.Support.Orders.Domain.Orders.Order",
        EntityKey = OrderId.ToString(CultureInfo.InvariantCulture),
        PropertyName = "Title",
        OldValue = oldValue,
        NewValue = oldValue + " (after)",
        Operation = "Modified",
        ChangedBy = changedBy,
        ChangedOn = Instant.AddMinutes(minutes),
    };

    private static List<IElement> Rows(IRenderedComponent<OrderHistory> cut) => [.. cut.FindAll("tbody tr")];

    private static List<string> Cells(IElement row) => [.. row.QuerySelectorAll("td").Select(td => td.TextContent.Trim())];

    private IElement? LoadMoreButton(IRenderedComponent<OrderHistory> cut) =>
        cut.FindAll("button").SingleOrDefault(b => b.TextContent.Trim() == Shared["AuditHistory.LoadMore"].Value);

    /// <summary>One call the page made to the audit history service.</summary>
    private sealed record HistoryCall(string RoutePrefix, string EntityAlias, string EntityKey, int Page, int PageSize, AuditHistoryOrder Order);

    /// <summary>Records every call and answers each page from <see cref="Serve"/>.</summary>
    private sealed class RecordingAuditHistory : IAuditHistoryUIService
    {
        private readonly Lock _gate = new();
        private readonly List<HistoryCall> _calls = [];

        public Func<int, int, IReadOnlyList<AuditHistoryEntryDTO>> Serve { get; set; } = (_, _) => [];

        public IReadOnlyList<HistoryCall> Calls
        {
            get
            {
                lock (_gate)
                {
                    return [.. _calls];
                }
            }
        }

        public Task<Result<IReadOnlyList<AuditHistoryEntryDTO>>> GetPageAsync(
            string routePrefix,
            string entityAlias,
            string entityKey,
            int page,
            int pageSize,
            AuditHistoryOrder order = AuditHistoryOrder.NewestFirst,
            CancellationToken cancellationToken = default)
        {
            lock (_gate)
            {
                _calls.Add(new HistoryCall(routePrefix, entityAlias, entityKey, page, pageSize, order));
            }

            return Task.FromResult(Result.Success(Serve(page, pageSize)));
        }
    }
}
