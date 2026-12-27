using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AngleSharp.Dom;
using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using MMCA.Common.Shared.Http;
using MMCA.Common.Testing.UI;
using MMCA.Common.UI.Common.Interfaces;
using Contoso.Support.Orders.Shared.Orders;
using Contoso.Support.UI.Web.Components.Pages;
using Contoso.Support.UI.Web.Services;
using Moq;
using MudBlazor;
using Xunit;

namespace Contoso.Support.UI.Web.Tests.Pages;

/// <summary>
/// The task page that changes one order's status and returns. Judged by what the user sees (the
/// current status, the refusal, the stale-version alert), what reaches the API (one conditional
/// status write carrying the version the page read) and where the user lands afterwards: the
/// <c>returnUrl</c> only when it is a path on this site, the order's own page otherwise.
/// </summary>
public sealed class OrderStatusChangePageTests : BunitComponentTestBase
{
    private const int OrderId = 5;

    private static readonly byte[] LoadedVersion = [3, 3, 3];
    private static readonly byte[] NewerVersion = [4, 4, 4];

    private readonly Mock<IToastService> _toast = new();
    private readonly FakeOrderApi _api = new();
    private readonly HttpClient _http;

    public OrderStatusChangePageTests()
    {
        Services.AddSingleton(_toast.Object);
        Services.AddSingleton(Mock.Of<IAppDialogService>());
        _http = new HttpClient(_api, disposeHandler: false) { BaseAddress = new Uri("http://api.test/") };
        Services.AddSingleton(new SupportApiClient(_http));

        // After every Services.Add call: SetRendererInfo freezes the service provider.
        SetRendererInfo(new RendererInfo("Server", isInteractive: true));
    }

    private IStringLocalizer<OrderStatusChange> L => Services.GetRequiredService<IStringLocalizer<OrderStatusChange>>();

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private string CurrentPath => new Uri(Nav.Uri).AbsolutePath;

    [Fact]
    public void ShowsTheOrdersCurrentStatus()
    {
        // InProgress, not the enum's first member, so a page showing a default would fail.
        var cut = RenderLoaded(returnUrl: null);

        cut.FindAll("p").Single(p => p.TextContent.Contains(L["Detail.Current"].Value, StringComparison.Ordinal))
            .TextContent.Should().Contain(L["Status.InProgress"].Value);
        _api.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task Confirm_SendsOneStatusChange_WithTheChosenStatusAndTheLoadedRowVersion()
    {
        var cut = RenderLoaded(returnUrl: "/orders");

        await Choose(cut, OrderStatus.Resolved);
        await SaveButton(cut).ClickAsync(new MouseEventArgs());

        await cut.WaitForAssertionAsync(() => CurrentPath.Should().Be("/orders"));
        var write = _api.Writes.Should().ContainSingle().Subject;
        write.Method.Should().Be(HttpMethod.Put);
        write.Path.Should().Be(string.Create(CultureInfo.InvariantCulture, $"/Orders/{OrderId}/status"));
        write.IfMatch.Should().Be(ConcurrencyETag.Format(LoadedVersion));
        ChosenStatus(write).Should().Be(OrderStatus.Resolved);
    }

    [Fact]
    public async Task Success_ReturnsToAnAppRelativeReturnUrl()
    {
        var cut = RenderLoaded(returnUrl: "/orders");

        await Choose(cut, OrderStatus.Resolved);
        await SaveButton(cut).ClickAsync(new MouseEventArgs());

        await cut.WaitForAssertionAsync(() => new Uri(Nav.Uri).PathAndQuery.Should().Be("/orders"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://evil.example/phish")]
    [InlineData("//evil.example/phish")]
    [InlineData("/\\evil.example/phish")]
    public async Task Success_ReturnsToTheOrdersOwnPage_WhenReturnUrlIsNotAnAppRelativePath(string? returnUrl)
    {
        var cut = RenderLoaded(returnUrl);

        await Choose(cut, OrderStatus.Resolved);
        await SaveButton(cut).ClickAsync(new MouseEventArgs());

        await cut.WaitForAssertionAsync(() => _api.Writes.Should().ContainSingle());
        await cut.WaitForAssertionAsync(() =>
        {
            var landed = new Uri(Nav.Uri);
            landed.Host.Should().Be(new Uri(Nav.BaseUri).Host);
            landed.PathAndQuery.Should().Be(DetailPath);
        });
    }

    [Fact]
    public async Task Refusal_StaysOnThePage_AndSaysSo()
    {
        const string refusal = "A closed order cannot move to that status.";
        _api.WriteAnswers.Enqueue(Problem(HttpStatusCode.UnprocessableEntity, "Invariant", "Order.StatusNotAllowed", refusal));
        var cut = RenderLoaded(returnUrl: "/orders");

        await Choose(cut, OrderStatus.Closed);
        await SaveButton(cut).ClickAsync(new MouseEventArgs());

        await cut.WaitForAssertionAsync(() => _toast.Verify(t => t.Error(It.Is<string>(m => m.Contains(refusal, StringComparison.Ordinal))), Times.Once));
        _api.Writes.Should().ContainSingle();
        CurrentPath.Should().Be(StatusPath);
        _toast.Verify(t => t.Success(It.IsAny<string>()), Times.Never);
        cut.FindAll("button").Should().Contain(b => b.TextContent.Trim() == L["Button.Save"].Value);
    }

    [Fact]
    public async Task Conflict_TellsTheUser_AndSendsNoSecondWriteOnItsOwn()
    {
        // Only the first write is refused: a page that retried with a fresher version would succeed
        // and navigate away, which the assertions below would catch.
        _api.WriteAnswers.Enqueue(Problem(HttpStatusCode.PreconditionFailed, "Conflict", "Concurrency.Conflict", "The order was changed by someone else."));
        var cut = RenderLoaded(returnUrl: "/orders");

        await Choose(cut, OrderStatus.Resolved);
        await SaveButton(cut).ClickAsync(new MouseEventArgs());

        await cut.WaitForAssertionAsync(() => cut.Markup.Should().Contain(L["Conflict.Message"].Value));
        _api.Writes.Should().ContainSingle();
        _api.Reads.Should().Be(1);
        CurrentPath.Should().Be(StatusPath);
    }

    [Fact]
    public async Task ConflictReload_ShowsTheStoredStatus_AndTheNextSaveCarriesTheNewRowVersion()
    {
        _api.WriteAnswers.Enqueue(Problem(HttpStatusCode.PreconditionFailed, "Conflict", "Concurrency.Conflict", "The order was changed by someone else."));
        var cut = RenderLoaded(returnUrl: "/orders");
        await Choose(cut, OrderStatus.Resolved);
        await SaveButton(cut).ClickAsync(new MouseEventArgs());
        await cut.WaitForAssertionAsync(() => cut.Markup.Should().Contain(L["Conflict.Message"].Value));

        // Someone else's change is what the API now holds.
        _api.Stored = Order(NewerVersion, OrderStatus.Resolved);
        await cut.FindAll("button").Single(b => b.TextContent.Trim() == L["Button.Reload"].Value).ClickAsync(new MouseEventArgs());

        await cut.WaitForAssertionAsync(() =>
            cut.FindAll("p").Single(p => p.TextContent.Contains(L["Detail.Current"].Value, StringComparison.Ordinal))
                .TextContent.Should().Contain(L["Status.Resolved"].Value));
        _api.Reads.Should().Be(2);
        cut.Markup.Should().NotContain(L["Conflict.Message"].Value);
        _api.Writes.Should().ContainSingle("the reload reads; it writes nothing");

        await Choose(cut, OrderStatus.Closed);
        await SaveButton(cut).ClickAsync(new MouseEventArgs());

        await cut.WaitForAssertionAsync(() => CurrentPath.Should().Be("/orders"));
        _api.Writes.Should().HaveCount(2);
        _api.Writes[1].IfMatch.Should().Be(ConcurrencyETag.Format(NewerVersion));
        ChosenStatus(_api.Writes[1]).Should().Be(OrderStatus.Closed);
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
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            return [.. L.GetAllStrings(includeParentCultures: false).Select(s => s.Name).Order(StringComparer.Ordinal)];
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _http.Dispose();
            _api.Dispose();
        }

        base.Dispose(disposing);
    }

    private static string StatusPath => string.Create(CultureInfo.InvariantCulture, $"/orders/{OrderId}/status");

    private static string DetailPath => string.Create(CultureInfo.InvariantCulture, $"/orders/{OrderId}");

    private static OrderDTO Order(byte[] rowVersion, OrderStatus status) => new()
    {
        Id = OrderId,
        RowVersion = rowVersion,
        Title = "Printer jammed",
        Description = "Paper stuck in tray 2",
        Status = status,
        RequesterUserId = 1,
    };

    private static OrderStatus ChosenStatus(Recorded write) =>
        JsonSerializer.Deserialize<StatusBody>(write.Body!, JsonSerializerOptions.Web)!.Status;

    private static (HttpStatusCode Status, string Body) Problem(HttpStatusCode status, string type, string code, string message)
    {
        var error = new JsonObject { ["code"] = code, ["message"] = message, ["type"] = type };
        var problem = new JsonObject { ["status"] = (int)status, ["title"] = message, ["errors"] = new JsonArray(error) };
        return (status, problem.ToJsonString());
    }

    private static IElement SaveButton(IRenderedComponent<OrderStatusChange> cut) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == cut.Services.GetRequiredService<IStringLocalizer<OrderStatusChange>>()["Button.Save"].Value);

    private static Task Choose(IRenderedComponent<OrderStatusChange> cut, OrderStatus status)
    {
        var select = cut.FindComponent<MudSelect<OrderStatus>>();
        return cut.InvokeAsync(() => select.Instance.SelectOption(status));
    }

    private IRenderedComponent<OrderStatusChange> RenderLoaded(string? returnUrl)
    {
        _api.Stored ??= Order(LoadedVersion, OrderStatus.InProgress);
        Nav.NavigateTo(returnUrl is null ? StatusPath : StatusPath + "?returnUrl=" + Uri.EscapeDataString(returnUrl));
        var cut = RenderUnderTest<OrderStatusChange>(parameters => parameters.Add(page => page.Id, OrderId));
        cut.WaitForAssertion(() => cut.FindComponents<MudSelect<OrderStatus>>().Should().ContainSingle());
        return cut;
    }

    private sealed record StatusBody(OrderStatus Status);

    /// <summary>One request as the API host received it.</summary>
    private sealed record Recorded(HttpMethod Method, string Path, string? IfMatch, string? Body);

    /// <summary>
    /// Stands in for the API host. A read answers <see cref="Stored"/> (404 when it is null); a write
    /// takes the next queued answer, or succeeds with 204. Every request is recorded.
    /// </summary>
    private sealed class FakeOrderApi : HttpMessageHandler
    {
        private readonly Lock _gate = new();
        private readonly List<Recorded> _requests = [];

        public OrderDTO? Stored { get; set; }

        public Queue<(HttpStatusCode Status, string Body)> WriteAnswers { get; } = new();

        public IReadOnlyList<Recorded> Writes
        {
            get
            {
                lock (_gate)
                {
                    return [.. _requests.Where(r => r.Method != HttpMethod.Get)];
                }
            }
        }

        public int Reads
        {
            get
            {
                lock (_gate)
                {
                    return _requests.Count(r => r.Method == HttpMethod.Get);
                }
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            var ifMatch = request.Headers.TryGetValues(ConcurrencyETag.IfMatchHeaderName, out var values) ? string.Join(",", values) : null;
            lock (_gate)
            {
                _requests.Add(new Recorded(request.Method, request.RequestUri!.AbsolutePath, ifMatch, body));
            }

            if (request.Method == HttpMethod.Get)
            {
                return Stored is { } order
                    ? Json(HttpStatusCode.OK, JsonSerializer.Serialize(order, JsonSerializerOptions.Web))
                    : Json(HttpStatusCode.NotFound, Problem(HttpStatusCode.NotFound, "NotFound", "Order.NotFound", "The order was not found.").Body);
            }

            return WriteAnswers.TryDequeue(out var answer)
                ? Json(answer.Status, answer.Body)
                : new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
