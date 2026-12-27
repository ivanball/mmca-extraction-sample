using Microsoft.EntityFrameworkCore.Design;
using MMCA.Common.Infrastructure.Persistence.DataSources;
using MMCA.Common.Infrastructure.Persistence.DbContexts;
using MMCA.Common.Infrastructure.Persistence.DbContexts.Design;

namespace Contoso.Support.Migrations.SqlServer.Orders;

/// <summary>
/// Design-time factory for the Orders database. Used by <c>dotnet ef migrations</c>; builds a
/// per-source context over the single Common <see cref="SQLServerDbContext"/> and discovers the
/// module's EF configurations from its Infrastructure assembly. The connection string is only used
/// by <c>migrations apply</c>/<c>database update</c>; <c>migrations add</c>/<c>script</c> never connect.
/// </summary>
/// <remarks>
/// The top-level connection string and the <c>Orders</c> entry carry the SAME value on purpose. That
/// is exactly what the host injects for the <c>Orders</c> data source at run time, and the resolver
/// collapses a logical name onto <c>Default</c> when the two connections match.
/// The scaffolded model therefore matches the running one, which matters for the framework tables that
/// are Default-source-only (<c>ScheduledJobs</c>). Point <c>SUPPORT_ORDERS_SQL</c> at a real database
/// to apply.
/// </remarks>
public sealed class DesignTimeSQLServerDbContextFactory : IDesignTimeDbContextFactory<SQLServerDbContext>
{
    public SQLServerDbContext CreateDbContext(string[] args) =>
        DesignTimeDbContextHelper.CreateSqlServer(args, options =>
        {
            var connectionString = Environment.GetEnvironmentVariable("SUPPORT_ORDERS_SQL")
                ?? "Server=localhost;Database=Support;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True";

            options.DataSourceName = "Orders";
            options.ConnectionStrings = new ConnectionStringSettings { SQLServerConnectionString = connectionString };
            options.DataSources["Orders"] = new DataSourceEntrySettings
            {
                SQLServerConnectionString = connectionString,
                SQLServerMigrationsAssembly = typeof(DesignTimeSQLServerDbContextFactory).Assembly.GetName().Name!,
            };

            // Framework tables that only exist when the host opts in. Keep these in step with the host's
            // AuditTrail:Enabled / Scheduler:Enabled / Webhooks:Enabled, or the scaffolded model drifts
            // from the running one.
            // Tenancy needs no flag here: the TenantId column follows from ITenantEntity on the entities.
            options.EnableAuditTrail = true;
            options.EnableScheduler = true;
            options.EnableWebhooks = true;
            options.AddConfigurationAssembly(typeof(Contoso.Support.Orders.Infrastructure.AssemblyReference).Assembly);

            // The assembly declaring the module's strongly typed identifiers (ADR-115), the same one the
            // host passes to AddStronglyTypedIds: without it a wrapped key has no converter and the
            // design-time model does not build.
            options.AddStronglyTypedIdAssembly(typeof(Contoso.Support.Orders.Shared.Orders.OrderDTO).Assembly);
        });
}
