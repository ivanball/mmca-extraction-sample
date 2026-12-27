using Microsoft.EntityFrameworkCore.Design;
using MMCA.Common.Infrastructure.Persistence.DataSources;
using MMCA.Common.Infrastructure.Persistence.DbContexts;
using MMCA.Common.Infrastructure.Persistence.DbContexts.Design;

namespace Contoso.Support.Migrations.SqlServer.Identity;

/// <summary>
/// Design-time factory for the Identity database. Used by <c>dotnet ef migrations</c>; builds a
/// per-source context over the single Common <see cref="SQLServerDbContext"/> and discovers the
/// module's EF configurations from its Infrastructure assembly. The connection string is only used
/// by <c>migrations apply</c>/<c>database update</c>; <c>migrations add</c>/<c>script</c> never connect.
/// </summary>
/// <remarks>
/// The top-level connection string and the <c>Identity</c> entry carry the SAME value on purpose. This is the
/// only database of the host that runs Identity, so it is that host's <c>Default</c> source, and the resolver
/// collapses a logical name onto <c>Default</c> when the two connections match. The scaffolded model then
/// has the framework tables that only exist there (<c>ScheduledJobs</c>), as the running one does. Point
/// <c>SUPPORT_IDENTITY_SQL</c> at a real database to apply.
/// </remarks>
public sealed class DesignTimeSQLServerDbContextFactory : IDesignTimeDbContextFactory<SQLServerDbContext>
{
    public SQLServerDbContext CreateDbContext(string[] args) =>
        DesignTimeDbContextHelper.CreateSqlServer(args, options =>
        {
            var connectionString = Environment.GetEnvironmentVariable("SUPPORT_IDENTITY_SQL")
                ?? "Server=localhost;Database=Support_Identity;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True";

            options.DataSourceName = "Identity";
            options.ConnectionStrings = new ConnectionStringSettings { SQLServerConnectionString = connectionString };
            options.DataSources["Identity"] = new DataSourceEntrySettings
            {
                SQLServerConnectionString = connectionString,
                SQLServerMigrationsAssembly = typeof(DesignTimeSQLServerDbContextFactory).Assembly.GetName().Name!,
            };

            // Framework tables that only exist when the host opts in. Keep these in step with the host's
            // AuditTrail:Enabled / Scheduler:Enabled, or the scaffolded model drifts from the running one.
            // Tenancy needs no flag here: the TenantId column follows from ITenantEntity on the account.
            // No EnableWebhooks: this service publishes no webhook.
            options.EnableAuditTrail = true;
            options.EnableScheduler = true;

            // The refresh sessions live with the accounts that own them (RefreshSessions:Enabled in
            // the host's settings).
            options.EnableRefreshSessions = true;
            options.AddConfigurationAssembly(typeof(Contoso.Support.Identity.Infrastructure.AssemblyReference).Assembly);
        });
}
