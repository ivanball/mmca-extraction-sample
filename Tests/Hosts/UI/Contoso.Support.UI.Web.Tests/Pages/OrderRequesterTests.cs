using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using MMCA.Common.Shared.Abstractions;
using MMCA.Common.Testing.UI;
using MMCA.Common.UI.Common.Interfaces;
using Contoso.Support.Orders.Shared.Orders;
using Contoso.Support.UI.Web.Components.Pages;
using Contoso.Support.UI.Web.Services;
using Moq;
using MudBlazor;
using Xunit;
using OrdersPage = Contoso.Support.UI.Web.Components.Pages.Orders;

namespace Contoso.Support.UI.Web.Tests.Pages;

/// <summary>
/// With sign-in in the app, a new order's requester is the person who is signed in: both create
/// forms (the quick form on the list page and the create page) send the signed-in account's id, and
/// neither asks the person for one.
/// </summary>
public sealed class OrderRequesterTests : BunitComponentTestBase
{
    private const int SignedInId = 77;

    private readonly RecordingOrdersApi _api = new();
    private readonly HttpClient _http;

    public OrderRequesterTests()
    {
        Services.AddSingleton(Mock.Of<IToastService>());
        Services.AddSingleton(Mock.Of<IAppDialogService>());
        _http = new HttpClient(_api, disposeHandler: false) { BaseAddress = new Uri("http://api.test/") };
        Services.AddSingleton(new SupportApiClient(_http));

        // After every Services.Add call: SetRendererInfo freezes the service provider.
        SetRendererInfo(new RendererInfo("Server", isInteractive: true));
    }

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    [Fact]
    public void ListPageQuickForm_SendsTheSignedInAccountAsRequester()
    {
        var cut = RenderAs<OrdersPage>(SignedIn(), _ => { });
        var l = Services.GetRequiredService<IStringLocalizer<OrdersPage>>();

        cut.FindAll("input")[0].Change("Printer jammed");
        cut.FindAll("input")[0].Blur();
        cut.FindAll("input")[1].Change("Paper stuck in tray 2");
        cut.FindAll("input")[1].Blur();
        cut.FindAll("button").Single(b => b.TextContent.Trim() == l["Button.Open"].Value).Click();

        cut.WaitForAssertion(() => _api.Posts.Should().ContainSingle());
        _api.Posts.Single()["requesterUserId"]!.GetValue<int>().Should().Be(SignedInId,
            "the requester is whoever is signed in, never a placeholder");
    }

    [Fact]
    public void CreatePage_SendsTheSignedInAccountAsRequester()
    {
        Nav.NavigateTo("/orders/new");
        var cut = RenderAs<OrderEdit>(SignedIn(), _ => { });
        var l = Services.GetRequiredService<IStringLocalizer<OrderEdit>>();
        cut.WaitForAssertion(() => cut.FindComponents<MudTextField<string>>().Should().NotBeEmpty());

        Type(cut, l["Field.Title"].Value, "Printer jammed");
        Type(cut, l["Field.Description"].Value, "Paper stuck in tray 2");
        cut.FindAll("button").Single(b => b.TextContent.Trim() == l["Button.Create"].Value).Click();

        cut.WaitForAssertion(() => _api.Posts.Should().ContainSingle());
        _api.Posts.Single()["requesterUserId"]!.GetValue<int>().Should().Be(SignedInId);
    }

    [Fact]
    public void ListPageQuickForm_DoesNotAskForARequester()
    {
        var cut = RenderAs<OrdersPage>(SignedIn(), _ => { });
        cut.WaitForAssertion(() => cut.FindComponents<MudTextField<string>>().Should().NotBeEmpty());

        // The list's own Requester column is not a question; only the form's input boxes are.
        cut.FindComponents<MudTextField<string>>().Select(box => box.Instance.Label ?? string.Empty)
            .Should().NotContain(
                label => label.Contains("requester", StringComparison.OrdinalIgnoreCase),
                "the requester is taken from the sign-in, so the form has no field for it");
        cut.FindComponents<MudNumericField<int>>().Should().BeEmpty("no number box asks for an account id");
    }

    [Fact]
    public void CreatePage_DoesNotAskForARequester()
    {
        Nav.NavigateTo("/orders/new");
        var cut = RenderAs<OrderEdit>(SignedIn(), _ => { });
        cut.WaitForAssertion(() => cut.FindComponents<MudTextField<string>>().Should().NotBeEmpty());

        cut.FindComponents<MudTextField<string>>().Select(box => box.Instance.Label ?? string.Empty)
            .Should().NotContain(label => label.Contains("requester", StringComparison.OrdinalIgnoreCase));
        cut.FindComponents<MudNumericField<int>>().Should().BeEmpty("no number box asks for an account id");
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

    private static ClaimsPrincipal SignedIn()
    {
        var id = SignedInId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("sub", id),
                new Claim(ClaimTypes.NameIdentifier, id),
                new Claim(ClaimTypes.Name, "Signed In Person"),
                new Claim(ClaimTypes.Email, "signed.in@example.test"),
                new Claim(ClaimTypes.Role, "Member"),
            ],
            authenticationType: "Test",
            ClaimTypes.Name,
            ClaimTypes.Role));
    }

    private static void Type(IRenderedComponent<OrderEdit> cut, string label, string text)
    {
        var box = cut.FindComponents<MudTextField<string>>().Single(b => b.Instance.Label == label);
        box.Find("input, textarea").Change(text);
        box.Find("input, textarea").Blur();
    }

    /// <summary>Stands in for the API host: records every create body and echoes it back as order 42; reads get an empty page.</summary>
    private sealed class RecordingOrdersApi : HttpMessageHandler
    {
        private readonly Lock _gate = new();
        private readonly List<JsonObject> _posts = [];

        public IReadOnlyList<JsonObject> Posts
        {
            get
            {
                lock (_gate)
                {
                    return [.. _posts];
                }
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Post && request.Content is not null)
            {
                var row = JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken))!.AsObject();
                lock (_gate)
                {
                    _posts.Add((JsonObject)row.DeepClone());
                }

                row["id"] = 42;
                row["rowVersion"] = Convert.ToBase64String([1]);
                row["status"] = 0;
                return Json(HttpStatusCode.Created, row.ToJsonString());
            }

            return request.RequestUri!.AbsolutePath.EndsWith("/42", StringComparison.Ordinal)
                ? Json(HttpStatusCode.NotFound, "{}")
                : Json(HttpStatusCode.OK, JsonSerializer.Serialize(new KeysetCollectionResult<OrderDTO>(), JsonSerializerOptions.Web));
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
