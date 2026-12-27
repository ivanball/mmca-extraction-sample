using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AngleSharp.Dom;
using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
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
using MudBlazor.Extensions;
using Xunit;

namespace Contoso.Support.UI.Web.Tests.Pages;

/// <summary>
/// The create-and-edit page of a order, judged by what the user sees and what reaches the API: the
/// writes it sends (how many, with which values and which <c>If-Match</c> precondition), where it
/// navigates afterwards, and the message a refused or stale save leaves on the page.
/// </summary>
public sealed class OrderEditPageTests : BunitComponentTestBase
{
    private const int OrderId = 7;
    private const int CreatedId = 42;

    private static readonly byte[] LoadedVersion = [1, 1, 1];
    private static readonly byte[] NewerVersion = [2, 2, 2];

    private readonly Mock<IToastService> _toast = new();
    private readonly FakeOrderApi _api = new();
    private readonly HttpClient _http;

    public OrderEditPageTests()
    {
        Services.AddSingleton(_toast.Object);
        Services.AddSingleton(Mock.Of<IAppDialogService>());
        _http = new HttpClient(_api, disposeHandler: false) { BaseAddress = new Uri("http://api.test/") };
        Services.AddSingleton(new SupportApiClient(_http));

        // After every Services.Add call: SetRendererInfo freezes the service provider.
        SetRendererInfo(new RendererInfo("Server", isInteractive: true));
    }

    private IStringLocalizer<OrderEdit> L => Services.GetRequiredService<IStringLocalizer<OrderEdit>>();

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private string CurrentPath => new Uri(Nav.Uri).AbsolutePath;

    [Fact]
    public void Create_ValidForm_SendsOneCreateWithTheEnteredValues_ThenOpensTheNewOrder()
    {
        var cut = RenderCreate();

        Type(cut, L["Field.Title"].Value, "Printer jammed");
        Type(cut, L["Field.Description"].Value, "Paper stuck in tray 2");
        Button(cut, L["Button.Create"].Value).Click();

        cut.WaitForAssertion(() => CurrentPath.Should().Be(string.Create(CultureInfo.InvariantCulture, $"/orders/{CreatedId}")));
        var write = _api.Writes.Should().ContainSingle().Subject;
        write.Method.Should().Be(HttpMethod.Post);
        write.Path.Should().Be("/Orders");
        var body = write.Json();
        body["title"]!.GetValue<string>().Should().Be("Printer jammed");
        body["description"]!.GetValue<string>().Should().Be("Paper stuck in tray 2");
    }

    [Fact]
    public void Create_EmptyTitle_SendsNothing_AndPutsTheMessageOnTheTitleField()
    {
        var cut = RenderCreate();

        Type(cut, L["Field.Description"].Value, "Paper stuck in tray 2");
        Button(cut, L["Button.Create"].Value).Click();

        cut.WaitForAssertion(() => Box(cut, L["Field.Title"].Value).Markup.Should().Contain(L["Validation.TitleRequired"].Value));
        Box(cut, L["Field.Description"].Value).Markup.Should().NotContain(L["Validation.DescriptionRequired"].Value);
        _api.Writes.Should().BeEmpty();
        CurrentPath.Should().Be("/orders/new");
    }

    [Fact]
    public void Create_ApiValidationAnswer_ShowsItsMessageOnTheMatchingField_AndStaysOnThePage()
    {
        const string refusal = "A order with this title is already open.";
        _api.WriteAnswers.Enqueue(Problem(HttpStatusCode.BadRequest, "Validation", "Order.TitleTaken", refusal, target: "Title"));
        var cut = RenderCreate();

        Type(cut, L["Field.Title"].Value, "Printer jammed");
        Type(cut, L["Field.Description"].Value, "Paper stuck in tray 2");
        Button(cut, L["Button.Create"].Value).Click();

        cut.WaitForAssertion(() => Box(cut, L["Field.Title"].Value).Markup.Should().Contain(refusal));
        Box(cut, L["Field.Description"].Value).Markup.Should().NotContain(refusal);
        _api.Writes.Should().ContainSingle();
        CurrentPath.Should().Be("/orders/new");
    }

    [Fact]
    public void Edit_OpensWithTheOrdersCurrentValues()
    {
        var cut = RenderEdit();

        Box(cut, L["Field.Title"].Value).Instance.GetState(x => x.Value).Should().Be("Printer jammed");
        Box(cut, L["Field.Description"].Value).Instance.GetState(x => x.Value).Should().Be("Paper stuck in tray 2");
        _api.Writes.Should().BeEmpty();
    }

    [Fact]
    public void Edit_Save_SendsOneUpdateCarryingTheLoadedRowVersion_ThenOpensTheOrder()
    {
        var cut = RenderEdit();

        Type(cut, L["Field.Title"].Value, "Printer jammed again");
        Button(cut, L["Button.Save"].Value).Click();

        cut.WaitForAssertion(() => CurrentPath.Should().Be(DetailPath));
        var write = _api.Writes.Should().ContainSingle().Subject;
        write.Method.Should().Be(HttpMethod.Put);
        write.Path.Should().Be(string.Create(CultureInfo.InvariantCulture, $"/Orders/{OrderId}"));
        write.IfMatch.Should().Be(ConcurrencyETag.Format(LoadedVersion));
        var body = write.Json();
        body["title"]!.GetValue<string>().Should().Be("Printer jammed again");
        body["description"]!.GetValue<string>().Should().Be("Paper stuck in tray 2");
    }

    [Fact]
    public void Edit_Conflict_TellsTheUser_AndSendsNoSecondWriteOnItsOwn()
    {
        // Only the first write is refused: a page that retried with a fresher version would succeed
        // and navigate away, which the assertions below would catch.
        _api.WriteAnswers.Enqueue(Problem(HttpStatusCode.PreconditionFailed, "Conflict", "Concurrency.Conflict", "The order was changed by someone else."));
        var cut = RenderEdit();

        Type(cut, L["Field.Title"].Value, "Mine");
        Button(cut, L["Button.Save"].Value).Click();

        cut.WaitForAssertion(() => cut.Markup.Should().Contain(L["Conflict.Message"].Value));
        _api.Writes.Should().ContainSingle();
        _api.Reads.Should().Be(1);
        CurrentPath.Should().Be(EditPath);
    }

    [Fact]
    public void Edit_ConflictReload_ReplacesTheFormValues_AndTheNextSaveCarriesTheNewRowVersion()
    {
        _api.WriteAnswers.Enqueue(Problem(HttpStatusCode.PreconditionFailed, "Conflict", "Concurrency.Conflict", "The order was changed by someone else."));
        var cut = RenderEdit();
        Type(cut, L["Field.Title"].Value, "Mine");
        Button(cut, L["Button.Save"].Value).Click();
        cut.WaitForAssertion(() => cut.Markup.Should().Contain(L["Conflict.Message"].Value));

        // Someone else's save is what the API now holds.
        _api.Stored = Order(NewerVersion, "Theirs");
        Button(cut, L["Button.Reload"].Value).Click();

        cut.WaitForAssertion(() => Box(cut, L["Field.Title"].Value).Instance.GetState(x => x.Value).Should().Be("Theirs"));
        _api.Reads.Should().Be(2);
        cut.Markup.Should().NotContain(L["Conflict.Message"].Value);
        _api.Writes.Should().ContainSingle("the reload reads; it writes nothing");

        Button(cut, L["Button.Save"].Value).Click();

        cut.WaitForAssertion(() => CurrentPath.Should().Be(DetailPath));
        _api.Writes.Should().HaveCount(2);
        _api.Writes[1].IfMatch.Should().Be(ConcurrencyETag.Format(NewerVersion));
        _api.Writes[1].Json()["title"]!.GetValue<string>().Should().Be("Theirs");
    }

    [Fact]
    public void Edit_MissingOrder_ShowsTheNotFoundState_AndNoForm()
    {
        _api.Stored = null;
        Nav.NavigateTo(EditPath);

        var cut = RenderUnderTest<OrderEdit>(parameters => parameters.Add(page => page.Id, OrderId));

        cut.WaitForAssertion(() => cut.Markup.Should().Contain(L["Load.Failed", OrderId].Value));
        cut.FindComponents<MudTextField<string>>().Should().BeEmpty();
        cut.FindAll("button").Should().NotContain(b => b.TextContent.Trim() == L["Button.Save"].Value);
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

    private static string EditPath => string.Create(CultureInfo.InvariantCulture, $"/orders/{OrderId}/edit");

    private static string DetailPath => string.Create(CultureInfo.InvariantCulture, $"/orders/{OrderId}");

    private static OrderDTO Order(byte[] rowVersion, string title) => new()
    {
        Id = OrderId,
        RowVersion = rowVersion,
        Title = title,
        Description = "Paper stuck in tray 2",
        Status = OrderStatus.Open,
        RequesterUserId = 1,
    };

    private static (HttpStatusCode Status, string Body) Problem(HttpStatusCode status, string type, string code, string message, string? target = null)
    {
        var error = new JsonObject { ["code"] = code, ["message"] = message, ["type"] = type };
        if (target is not null)
        {
            error["target"] = target;
        }

        var problem = new JsonObject { ["status"] = (int)status, ["title"] = message, ["errors"] = new JsonArray(error) };
        return (status, problem.ToJsonString());
    }

    private static IRenderedComponent<MudTextField<string>> Box(IRenderedComponent<OrderEdit> cut, string label) =>
        cut.FindComponents<MudTextField<string>>().Single(box => box.Instance.Label == label);

    private static void Type(IRenderedComponent<OrderEdit> cut, string label, string text)
    {
        Box(cut, label).Find("input, textarea").Change(text);
        Box(cut, label).Find("input, textarea").Blur();
    }

    private static IElement Button(IRenderedComponent<OrderEdit> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == text);

    private IRenderedComponent<OrderEdit> RenderCreate()
    {
        Nav.NavigateTo("/orders/new");
        var cut = RenderUnderTest<OrderEdit>(_ => { });
        cut.WaitForAssertion(() => cut.FindComponents<MudTextField<string>>().Should().NotBeEmpty());
        return cut;
    }

    private IRenderedComponent<OrderEdit> RenderEdit()
    {
        _api.Stored ??= Order(LoadedVersion, "Printer jammed");
        Nav.NavigateTo(EditPath);
        var cut = RenderUnderTest<OrderEdit>(parameters => parameters.Add(page => page.Id, OrderId));
        cut.WaitForAssertion(() => Box(cut, L["Field.Title"].Value).Instance.GetState(x => x.Value).Should().Be("Printer jammed"));
        return cut;
    }

    /// <summary>One request as the API host received it.</summary>
    private sealed record Recorded(HttpMethod Method, string Path, string? IfMatch, string? Body)
    {
        public JsonObject Json() => JsonNode.Parse(Body!)!.AsObject();
    }

    /// <summary>
    /// Stands in for the API host. A read answers <see cref="Stored"/> (404 when it is null); a write
    /// takes the next queued answer, or succeeds: a create echoes the posted fields back as order
    /// <see cref="CreatedId"/>, an update answers 204. Every request is recorded.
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

            if (WriteAnswers.TryDequeue(out var answer))
            {
                return Json(answer.Status, answer.Body);
            }

            if (request.Method == HttpMethod.Post)
            {
                var row = JsonNode.Parse(body!)!.AsObject();
                row["id"] = CreatedId;
                row["rowVersion"] = Convert.ToBase64String(LoadedVersion);
                row["status"] = (int)OrderStatus.Open;
                return Json(HttpStatusCode.Created, row.ToJsonString());
            }

            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
