using System.Net;
using MMCA.Common.Testing.Fixtures;
using Contoso.Support.Integration.Tests.Infrastructure;

namespace Contoso.Support.Integration.Tests.Orders;

/// <summary>
/// The Orders API with sign-in, end to end against the real API host and real SQL Server: a member
/// who registered and signed in lists orders with the bearer token, a visitor without one gets 401,
/// and the change history (<c>audit:view</c>) answers the seeded administrator but refuses a member.
/// </summary>
/// <param name="fixture">The booted host and its throwaway databases, shared by the class.</param>
public sealed class OrdersSignInEndToEndTests(SupportIntegrationTestFixture fixture)
    : IntegrationTestBase<SupportIntegrationTestFixture>(fixture), IClassFixture<SupportIntegrationTestFixture>
{
    private const string OrderHistoryPath = "Admin/AuditHistory/Order/1";

    [Fact]
    public async Task SignedInMember_ListsOrders_WithTheBearer()
    {
        using var callers = new ApiCallers(Fixture);
        var registered = await callers.RegisteredMemberAsync(SupportIntegrationTestFixture.FirstTenant);
        var member = await callers.SignedInAsync(SupportIntegrationTestFixture.FirstTenant, registered.Email!, registered.Password!);

        using var response = await member.SendAsync(HttpMethod.Get, "Orders");

        response.StatusCode.Should().Be(HttpStatusCode.OK, "a signed-in member lists the orders of their tenant");
    }

    [Fact]
    public async Task Visitor_ListingOrders_Gets401()
    {
        using var callers = new ApiCallers(Fixture);

        using var response = await callers.Visitor(SupportIntegrationTestFixture.FirstTenant).SendAsync(HttpMethod.Get, "Orders");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "the order endpoints require a signed-in caller");
    }

    [Fact]
    public async Task Member_ReadingTheChangeHistory_Gets403()
    {
        using var callers = new ApiCallers(Fixture);
        var member = await callers.RegisteredMemberAsync(SupportIntegrationTestFixture.FirstTenant);

        using var response = await member.SendAsync(HttpMethod.Get, OrderHistoryPath);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, "a member holds no audit:view");
    }

    [Fact]
    public async Task SeededAdministrator_ReadsTheChangeHistory()
    {
        using var callers = new ApiCallers(Fixture);
        var administrator = await callers.SeededAdministratorAsync();

        using var response = await administrator.SendAsync(HttpMethod.Get, OrderHistoryPath);

        response.StatusCode.Should().Be(HttpStatusCode.OK, "the Administrator role is granted audit:view");
    }

    [Fact]
    public async Task Visitor_ReadingTheChangeHistory_Gets401()
    {
        using var callers = new ApiCallers(Fixture);

        using var response = await callers.Visitor(SupportIntegrationTestFixture.FirstTenant).SendAsync(HttpMethod.Get, OrderHistoryPath);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "the change history is no longer anonymous");
    }
}
