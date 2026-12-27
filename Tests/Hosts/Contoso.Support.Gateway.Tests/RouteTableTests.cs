using System.Reflection;
using AwesomeAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Contoso.Support.Billing.API;
using Contoso.Support.Identity.API;
using Contoso.Support.Orders.API;

namespace Contoso.Support.Gateway.Tests;

/// <summary>
/// The route table in the gateway's <c>appsettings.json</c> against the controllers of the modules: a
/// controller nobody added a route for would answer 404 through the gateway and nowhere else.
/// </summary>
public sealed class RouteTableTests
{
    private static readonly IConfigurationSection Proxy = ReadProxySection();

    [Fact]
    public void EveryController_HasARoute_ToTheHostThatRunsIt()
    {
        var routes = Proxy.GetSection("Routes").GetChildren()
            .ToDictionary(route => route["Match:Path"]!, route => route["ClusterId"], StringComparer.Ordinal);

        (Assembly Api, string Cluster)[] owners =
        [
            (typeof(OrdersModule).Assembly, "orders"),
            (typeof(IdentityModule).Assembly, "identity"),
            (typeof(BillingModule).Assembly, "web"),
        ];

        foreach (var (api, cluster) in owners)
        {
            var paths = ControllerPaths(api).ToList();
            paths.Should().NotBeEmpty("{0} has controllers", api.GetName().Name);
            foreach (var path in paths)
            {
                routes.Should().Contain($"/{path}/{{**catch-all}}", cluster);
            }
        }
    }

    [Fact]
    public void ThePublicSigningKey_IsServedByTheIdentityService() =>
        Proxy["Routes:identity-well-known:ClusterId"].Should().Be("identity");

    [Theory]
    [InlineData("identity")]
    [InlineData("orders")]
    public void AServiceHost_IsCalledOverHttp2Only(string cluster)
    {
        Proxy[$"Clusters:{cluster}:HttpRequest:Version"].Should().Be("2.0");
        Proxy[$"Clusters:{cluster}:HttpRequest:VersionPolicy"].Should().Be(
            "RequestVersionExact",
            "without TLS there is no negotiation, and the service refuses HTTP/1.1");
    }

    private static IEnumerable<string> ControllerPaths(Assembly api) =>
        from type in api.GetTypes()
        where !type.IsAbstract && typeof(ControllerBase).IsAssignableFrom(type)
        from route in type.GetCustomAttributes<RouteAttribute>(inherit: false)
        select route.Template.Replace("[controller]", type.Name.Replace("Controller", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);

    private static IConfigurationSection ReadProxySection()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Contoso.Support.slnx")))
        {
            root = root.Parent ?? throw new InvalidOperationException("The solution folder was not found above the test output.");
        }

        return new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(root.FullName, "Source", "Hosts", "Contoso.Support.Gateway", "appsettings.json"), optional: false)
            .Build()
            .GetSection("ReverseProxy");
    }
}
