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
/// This declares the <c>Billing</c> data source plus a PLACEHOLDER top-level connection whose
/// identity matches no real database. A module added to an existing solution is never that
/// solution's <c>Default</c> source: the first module keeps that role. The placeholder matters
/// because the resolver seeds <c>Default</c> from a factory's single named entry when no top-level
/// connection exists (the same collapse a matching top-level value causes), which would scaffold the
/// Default-source-only framework tables (<c>ScheduledJobs</c>) into this module's migrations. They
/// are not in the running model, and EF refuses to migrate a database whose model has pending
/// changes, so the host would stop at startup rather than merely drift. The placeholder is never
/// used to connect. Point <c>SUPPORT_BILLING_SQL</c> at a real database to apply.
/// </remarks>
public sealed class DesignTimeSQLServerDbContextFactory : IDesignTimeDbContextFactory<SQLServerDbContext>
{
    public SQLServerDbContext CreateDbContext(string[] args) =>
        DesignTimeDbContextHelper.CreateSqlServer(args, options =>
        {
            var connectionString = Environment.GetEnvironmentVariable("SUPPORT_BILLING_SQL")
                ?? "Server=localhost;Database=Support;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True";

            options.DataSourceName = "Billing";

            // A deliberately unmatchable placeholder: with NO top-level connection the resolver seeds
            // Default from this factory's single named entry, which would pull the Default-source-only
            // framework tables (ScheduledJobs) into this module's migrations. Never used to connect.
            options.ConnectionStrings = new ConnectionStringSettings { SQLServerConnectionString = "Server=localhost;Database=__AppDefaultPlaceholder" };
            options.DataSources["Billing"] = new DataSourceEntrySettings
            {
                SQLServerConnectionString = connectionString,
                SQLServerMigrationsAssembly = typeof(DesignTimeSQLServerDbContextFactory).Assembly.GetName().Name!,
            };

            // Framework tables that only exist when the host opts in. Keep these in step with the host's
            // AuditTrail:Enabled / Scheduler:Enabled, or the scaffolded model drifts from the running one.
            // Tenancy needs no flag here: the TenantId column follows from ITenantEntity on the entities.
            // No EnableWebhooks: the webhook subscription table lives in the solution's Default source
            // only, and a module added to an existing solution is never that source.
            options.EnableAuditTrail = true;
            options.EnableScheduler = true;
            options.AddConfigurationAssembly(typeof(Contoso.Support.Billing.Infrastructure.AssemblyReference).Assembly);

            // The assembly declaring the module's strongly typed identifiers (ADR-115), the same one the
            // host passes to AddStronglyTypedIds: without it a wrapped key has no converter and the
            // design-time model does not build.
            options.AddStronglyTypedIdAssembly(typeof(Contoso.Support.Billing.Shared.Billing.InvoiceDTO).Assembly);
        });
}
