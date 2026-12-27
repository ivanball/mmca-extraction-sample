using System.Runtime.Loader;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using MMCA.Common.Application.Webhooks;
using MMCA.Common.Domain.Webhooks;
using MMCA.Common.Infrastructure.Persistence.AuditTrail;
using MMCA.Common.Infrastructure.Persistence.DbContexts;
using MMCA.Common.Infrastructure.Scheduling;

namespace Contoso.Support.Architecture.Tests;

/// <summary>
/// Keeps the design-time factory's framework-table flags in step with the host settings they mirror.
/// <c>EnableAuditTrail</c> and <c>EnableScheduler</c> are set by hand in the migrations project, and
/// <c>AuditTrail:Enabled</c> / <c>Scheduler:Enabled</c> are set in the appsettings of the host that runs the module: if the
/// two disagree, the next scaffolded migration adds or drops a table the running model does not
/// have, and nothing fails until a database is migrated.
/// <para>
/// The factory is the REAL one, loaded from the migrations project's build output rather than
/// referenced: a referenced migrations assembly lands in this project's output and its generated
/// migration code would count toward coverage. The test project carries a build-order-only
/// reference to it, so the output read here is never stale. Each flag is read through its effect,
/// whether the model the factory builds maps the table the flag gates, which is exactly the property
/// that has to match the host. No database is involved: the connection is never opened.
/// </para>
/// </summary>
public sealed class DesignTimeFactoryHostSettingsTests
{
    private static readonly string RepoRoot = ArchitectureMapBase.FindRepoRoot("Contoso.Support.slnx");

    [Theory]
    [InlineData("Orders", "Services", "Contoso.Support.Orders.Service")]
    [InlineData("Identity", "Services", "Contoso.Support.Identity.Service")]
    [InlineData("Billing", "Hosts", "Contoso.Support.Web")]
    public void FactoryFlags_MatchTheHostSettings_InEveryEnvironment(string module, string hostFolder, string host)
    {
        var model = BuildFactoryModel($"Contoso.Support.Migrations.SqlServer.{module}");
        (string Flag, string HostKey, bool FactoryValue)[] flags =
        [
            ("EnableAuditTrail", $"{AuditTrailSettings.SectionName}:{nameof(AuditTrailSettings.Enabled)}", model.FindEntityType(typeof(AuditTrailEntry)) is not null),
            ("EnableScheduler", $"{SchedulerSettings.SectionName}:{nameof(SchedulerSettings.Enabled)}", model.FindEntityType(typeof(ScheduledJobEntry)) is not null),
            ("EnableWebhooks", $"{WebhookSettings.SectionName}:{nameof(WebhookSettings.Enabled)}", model.FindEntityType(typeof(WebhookSubscription)) is not null),
        ];

        var mismatches = new List<string>();
        foreach (var (files, configuration) in HostConfigurations(Path.Combine(RepoRoot, "Source", hostFolder, host)))
        {
            foreach (var (flag, hostKey, factoryValue) in flags)
            {
                bool hostValue = configuration.GetValue<bool>(hostKey);
                if (hostValue != factoryValue)
                {
                    mismatches.Add($"{flag} is {factoryValue} on the design-time factory, but {hostKey} is {hostValue} in {files}");
                }
            }
        }

        mismatches.Should().BeEmpty(
            "the scaffolded model must match the running one; fix whichever side is wrong: {0}",
            string.Join("; ", mismatches));
    }

    /// <summary>
    /// The host's effective settings for its base file alone and for the base file overlaid with each
    /// <c>appsettings.{Environment}.json</c> beside it, the order the host itself layers them in.
    /// </summary>
    /// <param name="hostDirectory">The host's own folder.</param>
    /// <returns>Each layering, labelled by the files that produced it.</returns>
    private static IEnumerable<(string Files, IConfiguration Configuration)> HostConfigurations(string hostDirectory)
    {
        const string baseFile = "appsettings.json";
        File.Exists(Path.Combine(hostDirectory, baseFile)).Should().BeTrue($"the host's settings are read from {hostDirectory}");

        yield return (baseFile, new ConfigurationBuilder().SetBasePath(hostDirectory).AddJsonFile(baseFile).Build());

        foreach (string environmentFile in Directory.GetFiles(hostDirectory, "appsettings.*.json").Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal))
        {
            yield return (
                $"{baseFile} + {environmentFile}",
                new ConfigurationBuilder().SetBasePath(hostDirectory).AddJsonFile(baseFile).AddJsonFile(environmentFile).Build());
        }
    }

    /// <summary>
    /// Builds the model through the migrations project's own design-time factory, found by its
    /// interface so the test does not depend on the factory's class name.
    /// </summary>
    /// <param name="migrationsProjectName">The migrations project.</param>
    /// <returns>The finalized model the next <c>dotnet ef migrations add</c> would diff against.</returns>
    private static IModel BuildFactoryModel(string migrationsProjectName)
    {
        // The test runs from bin/<configuration>/<target framework>/, and the migrations project
        // builds to the same pair under its own folder.
        var testOutput = new DirectoryInfo(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));
        string assemblyPath = Path.Combine(
            RepoRoot,
            "Source",
            "Hosting",
            migrationsProjectName,
            "bin",
            testOutput.Parent!.Name,
            testOutput.Name,
            $"{migrationsProjectName}.dll");
        File.Exists(assemblyPath).Should().BeTrue($"the migrations project is built before this test project, to {assemblyPath}");

        var factoryType = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath).GetTypes()
            .Should().ContainSingle(t => t.IsClass && !t.IsAbstract && typeof(IDesignTimeDbContextFactory<SQLServerDbContext>).IsAssignableFrom(t))
            .Subject;

        var factory = (IDesignTimeDbContextFactory<SQLServerDbContext>)Activator.CreateInstance(factoryType)!;
        using var context = factory.CreateDbContext([]);
        return context.Model;
    }
}
