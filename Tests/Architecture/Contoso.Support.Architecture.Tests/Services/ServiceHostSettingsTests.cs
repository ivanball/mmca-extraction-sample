using Microsoft.Extensions.Configuration;

namespace Contoso.Support.Architecture.Tests.Services;

/// <summary>
/// The settings of the hosts under <c>Source/Services</c>, read from their own folders so no host starts.
/// Each service runs one module, all of them agree on the values they must share, and none of them has
/// the same value where they must differ.
/// </summary>
public sealed class ServiceHostSettingsTests
{
    private static readonly string RepoRoot = ArchitectureMapBase.FindRepoRoot("Contoso.Support.slnx");

    private static readonly string[] ServiceModules = ["Identity", "Orders"];

    [Fact]
    public void EveryServiceOnDisk_IsCoveredHere()
    {
        var onDisk = Directory.GetDirectories(Path.Combine(RepoRoot, "Source", "Services")).Select(Path.GetFileName);

        onDisk.Should().BeEquivalentTo(ServiceModules.Select(module => $"Contoso.Support.{module}.Service"));
    }

    [Fact]
    public void EachService_RunsItsOwnModule_AndNoOther()
    {
        foreach (var module in ServiceModules)
        {
            var enabled = Settings(module).GetSection("Modules").GetChildren()
                .Where(section => section.GetValue<bool>("Enabled"))
                .Select(section => section.Key);

            enabled.Should().Equal([module], "{0} is one module in a process of its own", module);
        }
    }

    [Theory]
    [InlineData("Application:Namespace")]
    [InlineData("Jwt:Audience")]
    [InlineData("Tenancy:HeaderName")]
    [InlineData("Tenancy:ClaimType")]
    public void AllServices_ShareOneValue(string key)
    {
        var values = ServiceModules.Select(module => Settings(module)[key]).Distinct(StringComparer.Ordinal).ToList();

        values.Should().ContainSingle("{0} is one contract between the hosts", key).Which.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("MessageBus:QueueName")]
    [InlineData("Cache:KeyPrefix")]
    public void EachService_HasItsOwnValue(string key)
    {
        var values = ServiceModules.Select(module => Settings(module)[key]).ToList();

        values.Should().NotContain(value => string.IsNullOrWhiteSpace(value)).And.OnlyHaveUniqueItems(
            "two hosts with the same {0} take each other's messages or cache entries",
            key);
    }

    [Fact]
    public void AllServices_KnowTheSameTenants()
    {
        var tenants = ServiceModules
            .Select(module => string.Join(',', Settings(module).GetSection("Tenancy:Tenants").GetChildren().Select(tenant => tenant.Key)))
            .Distinct(StringComparer.Ordinal);

        tenants.Should().ContainSingle("a tenant one service knows and another refuses is half a tenant")
            .Which.Should().NotBeEmpty();
    }

    [Fact]
    public void OnlyTheIdentityService_NamesAnIssuerAndASigningAlgorithm()
    {
        Settings("Identity")["Jwt:Issuer"].Should().NotBeNullOrWhiteSpace();
        Settings("Identity")["Jwt:SigningAlgorithm"].Should().Be("RS256", "the other hosts hold the public half only");
        Settings("Orders")["Jwt:SigningAlgorithm"].Should().BeNull("this service signs no token");
    }

    private static IConfiguration Settings(string module) =>
        new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(RepoRoot, "Source", "Services", $"Contoso.Support.{module}.Service", "appsettings.json"), optional: false)
            .Build();
}
