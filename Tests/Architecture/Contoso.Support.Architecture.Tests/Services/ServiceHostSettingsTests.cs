using Microsoft.Extensions.Configuration;

namespace Contoso.Support.Architecture.Tests.Services;

/// <summary>
/// The settings of the two services and of the host that still runs Billing, read from their own folders so no host starts.
/// Each host runs one module, all of them agree on the values they must share, and none of them has
/// the same value where they must differ.
/// </summary>
public sealed class ServiceHostSettingsTests
{
    private static readonly string RepoRoot = ArchitectureMapBase.FindRepoRoot("Contoso.Support.slnx");

    private static readonly string[] ServiceModules = ["Identity", "Orders"];

    private static readonly string[] AllModules = [.. ServiceModules, "Billing"];

    [Fact]
    public void EveryServiceOnDisk_IsCoveredHere()
    {
        var onDisk = Directory.GetDirectories(Path.Combine(RepoRoot, "Source", "Services")).Select(Path.GetFileName);

        onDisk.Should().BeEquivalentTo(ServiceModules.Select(module => $"Contoso.Support.{module}.Service"));
    }

    [Fact]
    public void EachHost_RunsItsOwnModule_AndNoOther()
    {
        foreach (var module in AllModules)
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
    public void AllHosts_ShareOneValue(string key)
    {
        var values = AllModules.Select(module => Settings(module)[key]).Distinct(StringComparer.Ordinal).ToList();

        values.Should().ContainSingle("{0} is one contract between the hosts", key).Which.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("MessageBus:QueueName")]
    [InlineData("Cache:KeyPrefix")]
    public void EachHost_HasItsOwnValue(string key)
    {
        var values = AllModules.Select(module => Settings(module)[key]).ToList();

        values.Should().NotContain(value => string.IsNullOrWhiteSpace(value)).And.OnlyHaveUniqueItems(
            "two hosts with the same {0} take each other's messages or cache entries",
            key);
    }

    [Fact]
    public void AllHosts_KnowTheSameTenants()
    {
        var tenants = AllModules
            .Select(module => string.Join(',', Settings(module).GetSection("Tenancy:Tenants").GetChildren().Select(tenant => tenant.Key)))
            .Distinct(StringComparer.Ordinal);

        tenants.Should().ContainSingle("a tenant one service knows and another refuses is half a tenant")
            .Which.Should().NotBeEmpty();
    }

    [Fact]
    public void EachHost_HasOneDatabase_AndNoOtherHostNamesIt()
    {
        var databases = new List<string>();
        foreach (var module in AllModules)
        {
            var settings = Settings(module);
            settings["ConnectionStrings:SQLServerConnectionString"].Should().BeNull("the host's one database is its default source");
            settings.GetSection("DataSources").GetChildren().Select(source => source.Key).Should().ContainSingle().Which.Should().Be(module);
            databases.Add(DatabaseOf(settings[$"DataSources:{module}:SQLServerConnectionString"]!));
        }

        databases.Should().OnlyHaveUniqueItems("a database two hosts share is not a database per service");
    }

    [Fact]
    public void OnlyTheIdentityService_NamesAnIssuerAndASigningAlgorithm()
    {
        Settings("Identity")["Jwt:Issuer"].Should().NotBeNullOrWhiteSpace();
        Settings("Identity")["Jwt:SigningAlgorithm"].Should().Be("RS256", "the other hosts hold the public half only");
        Settings("Orders")["Jwt:SigningAlgorithm"].Should().BeNull("this service signs no token");
        Settings("Billing")["Jwt:SigningAlgorithm"].Should().BeNull("this host signs no token any more");
    }

    private static string DatabaseOf(string connectionString) =>
        connectionString.Split(';').Single(part => part.StartsWith("Database=", StringComparison.Ordinal));

    private static IConfiguration Settings(string module)
    {
        var host = module == "Billing"
            ? Path.Combine("Hosts", "Contoso.Support.Web")
            : Path.Combine("Services", $"Contoso.Support.{module}.Service");

        return new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(RepoRoot, "Source", host, "appsettings.json"), optional: false)
            .Build();
    }
}
