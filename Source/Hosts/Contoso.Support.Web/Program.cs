using MMCA.Common.API;
using MMCA.Common.API.Startup;
using MMCA.Common.API.Startup.Auth;
using MMCA.Common.Application;
using MMCA.Common.Application.Modules;
using MMCA.Common.Aspire;
using MMCA.Common.Azure;
using MMCA.Common.Infrastructure;
using MMCA.Common.Infrastructure.Webhooks;
using Contoso.Support.Billing.API;
using Contoso.Support.Billing.API.Resources;
using Contoso.Support.Billing.Shared.Billing.IntegrationEvents;
using Contoso.Support.Orders.Shared.Orders.IntegrationEvents;

var builder = WebApplication.CreateBuilder(args);

// Azure wiring (MMCA.Common.Azure). Each of the three calls does nothing until its own setting is
// present, so a local run is unchanged; a deployment to Azure sets them (the SQL Server scaffold's
// infra/main.bicep sets the last two). The package also carries the SqlClient Entra provider that a
// connection string with Authentication=Active Directory Managed Identity needs, with no call at all.
//   AddAzureKeyVaultConfiguration  KeyVault:Uri layers the vault over configuration. First, so every
//       registration below reads the merged result.
//   AddAzureMonitorExporter        APPLICATIONINSIGHTS_CONNECTION_STRING exports telemetry. After
//       AddServiceDefaults, whose filter processors have to run before the exporter.
//   AddAzureDataProtection         DataProtection:BlobStorageUri persists the key ring the webhook
//       secrets are protected under, so a restart or a second replica can still read them.
builder.AddAzureKeyVaultConfiguration();

// OpenTelemetry, health checks, service discovery, and HTTP resilience (MMCA.Common.Aspire).
builder.AddServiceDefaults();
builder.AddAzureMonitorExporter();
builder.AddAzureDataProtection();

var services = builder.Services;

// Module host (MMCA.Common.API): binds ApplicationSettings (validated on start) and the Modules
// section, builds the ModuleLoader and registers it as a singleton. It does NOT run discovery: that
// happens inside the application pipeline below, through moduleHost.RegisterModules. The host names
// the module assemblies discovery scans, one marker type per module. Naming them is what makes
// discovery deterministic: a referenced assembly no code path has touched yet is not loaded, so it
// would be silently absent from any ambient scan. build/add-module.ps1 appends new modules here.
using var loggerFactory = LoggerFactory.Create(logging => logging.AddConsole());
var moduleHost = builder.AddModuleHost(
    [
        typeof(BillingModule).Assembly,
    ],
    loggerFactory.CreateLogger<ModuleLoader>());

// The database is REQUIRED: a host that cannot resolve its own connection string fails fast at
// startup rather than reporting healthy and taking traffic it cannot serve. Redis/RabbitMQ checks
// come along when configured but are tagged "optional" upstream, so they report on /health WITHOUT
// gating /health/ready: a dependency the app degrades gracefully without must never pull every
// replica from rotation.
builder.AddInfrastructureHealthChecks(requireDatabase: true);

services.AddCommonCors(builder.Configuration);
services.AddCommonApiVersioning();
// Bound to the RateLimiting section: see the note on RateLimiting:AnonymousPermitLimit there.
services.AddCommonRateLimiting(builder.Configuration);
services.AddOutputCache(options => options.AddBasePolicy(policy => policy.NoCache()));
services.AddCommonResponseCompression();

// Authentication. Sign-in lives in the Identity service, so this host signs nothing: it checks each
// token against the public key that service publishes. Two settings, both required, and startup fails
// without either: Authentication:JwtBearer:Authority, the address the key is read from (the gateway),
// and Jwt:Audience, the audience the issuer stamps on its tokens (ADR-004).
// HTTPS is required for that address everywhere except Development. An authority that can only be
// reached over cleartext opts out per environment with
// Authentication:JwtBearer:RequireHttpsMetadata = false, which logs one startup warning.
var jwtAuthority = builder.Configuration["Authentication:JwtBearer:Authority"]
    ?? throw new InvalidOperationException("Authentication:JwtBearer:Authority is not configured.");
services.AddForwardedJwtBearer(
    authority: jwtAuthority,
    audience: JwtAudience.RequireConfigured(builder.Configuration[JwtAudience.ConfigKey]),
    configuration: builder.Configuration,
    environment: builder.Environment);

services.AddCommonExceptionHandlers();

services.AddInfrastructure(builder.Configuration);

// Strongly typed identifiers (ADR-115): one assembly per module Shared project; build/add-module.ps1
// appends new modules here.
System.Reflection.Assembly[] identifierAssemblies =
[
    typeof(Contoso.Support.Billing.Shared.Billing.InvoiceDTO).Assembly,
];
services.AddStronglyTypedIds(identifierAssemblies);

// Enterprise capability opt-ins. Each one is inert until the matching configuration section turns it
// on, and each is a single call on top of AddInfrastructure:
//   AddAuditTrail      field-level change history for IAuditedEntity aggregates (Invoice), written in
//                      the same transaction as the data, plus the audit-trail-cleanup retention job.
//   AddScheduledJobs   the cron runner over the ScheduledJobs table in the Default source. It is what
//                      actually RUNS the retention job AddAuditTrail registers, so the two travel
//                      together here.
//   AddMultiTenancy    binds and validates the Tenancy section. The resolution middleware is already
//                      part of UseCommonMiddlewarePipeline(), so there is no second call to make.
//   AddWebhooks        outbound webhooks. Off here (Webhooks:Enabled): the subscription table and the
//                      screen that manages it went with the Orders service.
services.AddAuditTrail(builder.Configuration);
services.AddScheduledJobs(builder.Configuration);
services.AddMultiTenancy(builder.Configuration);
services.AddWebhooks(builder.Configuration);

services.AddAPI(moduleHost.ModulesSettings, builder.Configuration);

// Contribute the Billing module's error-code translations to the edge localizer (ADR-027).
services.AddErrorResources<BillingErrorResources>();

// Query caching is a host opt-in (ADR-026): GetInvoiceByIdQuery is IQueryCacheable and every invoice
// command is ICacheInvalidating, but the caching decorator pair is registered only for a host that
// asks for it. It is a flag the pipeline reads, so it must come BEFORE AddMmcaApplicationPipeline
// (after the seal it throws). Without it both markers are inert: nothing is cached or evicted.
services.AddQueryCaching();

// Application pipeline (ADR-014). AddMmcaApplicationPipeline runs AddApplication() first, then each
// Register step below in order, then AddApplicationDecorators() LAST, and seals the collection.
// Decoration only wraps registrations that already exist, so a handler registered after the
// decorators would run with no feature gate, authorization, validation or transaction; with the
// pipeline sealed, that mistake throws at startup instead of shipping silently. Everything that can
// contribute or replace a command/query handler belongs inside; registrations that cannot
// (infrastructure, the opt-ins, API, error resources, health checks) stay outside, where their order
// relative to the decorators does not matter.
services.AddMmcaApplicationPipeline(pipeline => pipeline
    // Module discovery over the assemblies named at AddModuleHost above.
    .Register(moduleHost.RegisterModules)

    // The broker (MessageBus:Provider and its connection string arrive as configuration). Over a
    // broker a host receives only the events it names here: the one Orders publishes, which now comes
    // from another process, and Billing's own.
    .Register(s => s.AddBrokerMessaging(
        builder.Configuration,
        consumers => consumers
            .RegisterIntegrationEventConsumer<OrderOpenedIntegrationEvent>()
            .RegisterIntegrationEventConsumer<InvoiceOpenedIntegrationEvent>()))

    // The outbound webhook delivery handler (AddWebhooks above is its infrastructure half). Inside
    // the pipeline so the decorators wrap it like every other command handler.
    .AddWebhookDelivery());

services.AddModuleHealthChecks(moduleHost.ModuleLoader);

var app = builder.Build();

// Applies migrations / runs seeders per ApplicationSettings.DatabaseInitStrategy.
await app.Services.InitializeDatabaseAsync(moduleHost.ApplicationSettings, moduleHost.ModuleLoader);

app.MapDefaultEndpoints();
app.UseCommonMiddlewarePipeline();

await app.RunAsync();
