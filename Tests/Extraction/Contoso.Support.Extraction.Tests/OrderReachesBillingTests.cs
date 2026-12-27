using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using MMCA.Common.Shared.Abstractions;
using MMCA.Common.Testing.Fixtures;
using Contoso.Support.Billing.Shared.Billing;
using Contoso.Support.Extraction.Tests.Infrastructure;
using Contoso.Support.Orders.Shared.Orders;

namespace Contoso.Support.Extraction.Tests;

/// <summary>
/// The one thing the split had to keep: an order placed in one process opens an invoice in another. The
/// test signs in through the gateway, places the order through the gateway, and waits for the invoice
/// through the gateway.
/// </summary>
/// <param name="fixture">The running application, shared by every class.</param>
[Collection(SplitAppCollection.Name)]
public sealed class OrderReachesBillingTests(SplitAppFixture fixture) : IntegrationTestBase<SplitAppFixture>(fixture)
{
    private static readonly TimeSpan DeliveryTimeout = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task AnOrder_PlacedInTheOrdersService_OpensAnInvoice_InTheOtherProcess()
    {
        new[] { Fixture.Gateway.Id, Fixture.Identity.Id, Fixture.Orders.Id, Fixture.Web.Id }
            .Should().OnlyHaveUniqueItems("the four hosts are four processes");
        using var callers = new ApiCallers(Fixture);
        var registered = await callers.RegisteredMemberAsync(SplitAppFixture.FirstTenant);
        var member = await callers.SignedInAsync(SplitAppFixture.FirstTenant, registered.Email!, registered.Password!);

        var order = await PlaceOrderAsync(member);
        var invoice = await WaitForInvoiceAsync(member, "Order " + order.Id.ToString(CultureInfo.InvariantCulture));

        invoice.RequesterUserId.Should().Be(member.UserId, "the event names who placed the order");

        // The invoice belongs to the tenant of the order, although no request reached Billing: the tenant
        // travelled with the message.
        var stranger = await callers.RegisteredMemberAsync(SplitAppFixture.SecondTenant);
        (await InvoicesAsync(stranger)).Should().NotContain(other => other.Title == invoice.Title);

        // One invoice, and the two databases really are two: neither holds the other's table.
        (await InvoicesAsync(member)).Where(other => other.Title == invoice.Title).Should().ContainSingle();
        (await Fixture.CountAsync("Support_Orders", "SELECT COUNT(*) FROM sys.schemas WHERE name = 'Billing'")).Should().Be(0);
        (await Fixture.CountAsync("Support_Billing", "SELECT COUNT(*) FROM sys.schemas WHERE name = 'Orders'")).Should().Be(0);
    }

    [Fact]
    public async Task AStranger_CannotNameATenant_ThroughTheGateway()
    {
        using var client = Fixture.CreateStrangerClient();
        client.DefaultRequestHeaders.Add(ApiCallers.TenantHeader, SplitAppFixture.FirstTenant);

        using var response = await client.PostAsJsonAsync(
            new Uri("Auth/login", UriKind.Relative),
            new { Email = Fixture.AdministratorEmail, Password = Fixture.AdministratorPassword },
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, "without the shared secret the gateway drops the header, and a request with no tenant is refused");
    }

    private static async Task<OrderDTO> PlaceOrderAsync(ApiCaller caller)
    {
        using var response = await caller.SendAsync(HttpMethod.Post, "Orders", new
        {
            Title = "Placed through the gateway",
            Description = "Placed by the end-to-end test",
            RequesterUserId = caller.UserId,
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<OrderDTO>())!;
    }

    private static async Task<IReadOnlyCollection<InvoiceDTO>> InvoicesAsync(ApiCaller caller)
    {
        using var response = await caller.SendAsync(HttpMethod.Get, "Billing/cursor?sortColumn=id&sortDirection=desc&pageSize=50");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return [.. (await response.Content.ReadFromJsonAsync<KeysetCollectionResult<InvoiceDTO>>())!.Items];
    }

    private async Task<InvoiceDTO> WaitForInvoiceAsync(ApiCaller caller, string title)
    {
        var waited = Stopwatch.StartNew();
        while (waited.Elapsed < DeliveryTimeout)
        {
            var invoice = (await InvoicesAsync(caller)).FirstOrDefault(candidate => candidate.Title == title);
            if (invoice is not null)
            {
                return invoice;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), TestContext.Current.CancellationToken);
        }

        throw new TimeoutException(
            $"No invoice '{title}' within {DeliveryTimeout}.{Environment.NewLine}ORDERS{Environment.NewLine}{Fixture.Orders.Log()}{Environment.NewLine}WEB{Environment.NewLine}{Fixture.Web.Log()}");
    }
}
