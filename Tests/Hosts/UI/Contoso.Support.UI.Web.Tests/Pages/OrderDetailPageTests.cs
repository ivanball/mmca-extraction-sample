using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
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
/// The detail page's text boxes stop at the length the API accepts, so a user cannot type past the
/// limit and learn about it only from a rejected save. Each box is found by its label and judged by the
/// <c>maxlength</c> it renders.
/// </summary>
public sealed class OrderDetailPageTests : BunitComponentTestBase
{
    private const int OrderId = 1;

    private const int ChildId = 7;

    private readonly FakeOrderApi _api = new();
    private readonly HttpClient _http;

    public OrderDetailPageTests()
    {
        Services.AddSingleton(Mock.Of<IToastService>());
        Services.AddSingleton(Mock.Of<IAppDialogService>());
        _http = new HttpClient(_api, disposeHandler: false) { BaseAddress = new Uri("http://api.test/") };
        Services.AddSingleton(new SupportApiClient(_http));

        // After every Services.Add call: SetRendererInfo freezes the service provider.
        SetRendererInfo(new RendererInfo("Server", isInteractive: true));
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

    private IStringLocalizer<OrderDetail> L => Services.GetRequiredService<IStringLocalizer<OrderDetail>>();

    [Fact]
    public void DetailsForm_CapsEachBox_AtTheLengthTheApiAccepts()
    {
        var cut = RenderLoaded();

        MaxLengths(cut, L["Field.Title"].Value).Should().Equal(Rendered(OrderDTO.TitleMaxLength));
        MaxLengths(cut, L["Field.Description"].Value).Should().Equal(Rendered(OrderDTO.DescriptionMaxLength));
    }

    [Fact]
    public void ChildBoxes_CapTheBody_AtTheLengthTheApiAccepts()
    {
        var cut = RenderLoaded();

        // The add box is always on the page; the edit box appears once its button is pressed.
        cut.Find($"button[aria-label=\"{L["Aria.EditComment", ChildId].Value}\"]").Click();

        cut.WaitForAssertion(() => MaxLengths(cut, L["Field.Comment"].Value)
            .Should().Equal(Rendered(OrderCommentDTO.BodyMaxLength), Rendered(OrderCommentDTO.BodyMaxLength)));
    }

    private static string Rendered(int maxLength) => maxLength.ToString(CultureInfo.InvariantCulture);

    private static List<string?> MaxLengths(IRenderedComponent<OrderDetail> cut, string label) =>
        cut.FindComponents<MudTextField<string>>()
            .Where(box => box.Instance.Label == label)
            .Select(box => box.Find("input, textarea").GetAttribute("maxlength"))
            .ToList();

    private IRenderedComponent<OrderDetail> RenderLoaded()
    {
        var cut = RenderUnderTest<OrderDetail>(parameters => parameters.Add(page => page.Id, OrderId));
        cut.WaitForAssertion(() => cut.FindComponents<MudTextField<string>>().Should().NotBeEmpty());
        return cut;
    }

    /// <summary>Stands in for the API host: every read answers the one order.</summary>
    private sealed class FakeOrderApi : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var order = new OrderDTO
            {
                Id = OrderId,
                RowVersion = [1],
                Title = "Printer jammed",
                Description = "Paper stuck in tray 2",
                Status = OrderStatus.Open,
                RequesterUserId = 1,
                Comments = [new OrderCommentDTO { Id = OrderCommentId.From(ChildId), Body = "Tried tray 1", AuthorUserId = 1 }],
            };

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(order, JsonSerializerOptions.Web), Encoding.UTF8, "application/json"),
            });
        }
    }
}
