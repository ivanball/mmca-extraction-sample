using Microsoft.EntityFrameworkCore.Design;
using MMCA.Common.Infrastructure.Persistence.DataSources;
using MMCA.Common.Infrastructure.Persistence.DbContexts;
using MMCA.Common.Infrastructure.Persistence.DbContexts.Design;

namespace Contoso.Support.Migrations.SqlServer.Billing;

/// <summary>
/// Design-time factory for the Billing database. Used by <c>dotnet ef migrations</c>; builds a
/// per-source context over the single Common <see cref="SQLServerDbContext"/> and discovers the
/// module's EF configurations from its Infrastructure assembly. The connection string is only used
/// by <c>migrations apply</c>/<c>database update</c>; <c>migrations add</c>/<c>script</c> never connect.
/// </summary>
/// <remarks>
/// The top-level connection string and the <c>Billing</c> entry carry the SAME value on purpose. This is the
/// only database of the host that runs Billing, so it is that host's <c>Default</c> source, and the resolver
/// collapses a logical name onto <c>Default</c> when the two connections match. The scaffolded model then
/// has the framework tables that only exist there (<c>ScheduledJobs</c>), as the running one does. Point
/// <c>SUPPORT_BILLING_SQL</c> at a real database to apply.
/// </remarks>
public sealed class DesignTimeSQLServerDbContextFactory : IDesignTimeDbContextFactory<SQLServerDbContext>
{
    public SQLServerDbContext CreateDbContext(string[] args) =>
        DesignTimeDbContextHelper.CreateSqlServer(args, options =>
        {
            var connectionString = Environment.GetEnvironmentVariable("SUPPORT_BILLING_SQL")
                ?? "Server=localhost;Database=Support_Billing;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True";

            options.DataSourceName = "Billing";
            options.ConnectionStrings = new ConnectionStringSettings { SQLServerConnectionString = connectionString };
            options.DataSources["Billing"] = new DataSourceEntrySettings
            {
                SQLServerConnectionString = connectionString,
                SQLServerMigrationsAssembly = typeof(DesignTimeSQLServerDbContextFactory).Assembly.GetName().Name!,
            };

            // Framework tables that only exist when the host opts in. Keep these in step with the host's
            // AuditTrail:Enabled / Scheduler:Enabled, or the scaffolded model drifts from the running one.
            // Tenancy needs no flag here: the TenantId column follows from ITenantEntity on the entities.
            // No EnableWebhooks: webhooks are off in the host that runs this module.
            options.EnableAuditTrail = true;
            options.EnableScheduler = true;
            options.AddConfigurationAssembly(typeof(Contoso.Support.Billing.Infrastructure.AssemblyReference).Assembly);

            // The assembly declaring the module's strongly typed identifiers (ADR-115), the same one the
            // host passes to AddStronglyTypedIds: without it a wrapped key has no converter and the
            // design-time model does not build.
            options.AddStronglyTypedIdAssembly(typeof(Contoso.Support.Billing.Shared.Billing.InvoiceDTO).Assembly);
        });
}
