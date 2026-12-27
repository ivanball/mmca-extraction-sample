using MMCA.Common.API;
using MMCA.Common.API.Authorization;
using MMCA.Common.Application;
using MMCA.Common.Azure;
using MMCA.Common.Infrastructure;
using MMCA.Common.Infrastructure.Webhooks;
using MMCA.Common.ServiceHost;
using Contoso.Support.Identity.Shared.Users;
using Contoso.Support.Orders.API;
using Contoso.Support.Orders.API.Resources;
using Contoso.Support.Orders.Shared.Orders;
using Contoso.Support.Orders.Shared.Orders.IntegrationEvents;

// The Orders module as a process of its own. AddMmcaServiceHost runs the same registrations the
// monolith's Program.cs writes out by hand; what is left here is what only this host can decide.
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();

var host = builder.AddMmcaServiceHost(new()
{
    LogFilePath = "logs/OrdersService.txt",
    ModuleAssemblies = [typeof(OrdersModule).Assembly],
    ConfigureConfigurationSources = b => b.AddAzureKeyVaultConfiguration(),
    AfterServiceDefaults = b =>
    {
        b.AddAzureMonitorExporter();
        b.AddAzureDataProtection();
    },
    ConfigureServices = b =>
    {
        b.Services.AddStronglyTypedIds(typeof(OrderDTO).Assembly);
        b.Services.AddErrorResources<OrdersErrorResources>();
        b.Services.AddQueryCaching();

        // The opt-ins the monolith turned on for this module. AddMmcaServiceHost turns none of them on
        // by itself: without AddMultiTenancy, for one, no request would resolve a tenant.
        b.Services.AddPermissions(IdentityPermissions.Grant);
        b.Services.AddAuditTrail(b.Configuration);
        b.Services.AddScheduledJobs(b.Configuration);
        b.Services.AddMultiTenancy(b.Configuration);
        b.Services.AddWebhooks(b.Configuration);
    },
    ConfigurePipeline = (pipeline, moduleHost) => pipeline
        .Register(moduleHost.RegisterModules)

        // The events this service receives over a broker: its own, which the module also handles. With
        // no broker configured this call keeps the in-process bus, and the declaration does nothing.
        .Register(services => services.AddBrokerMessaging(
            builder.Configuration,
            consumers => consumers.RegisterIntegrationEventConsumer<OrderOpenedIntegrationEvent>()))
        .AddWebhookDelivery(),
});

var app = builder.Build();
await app.UseMmcaServiceHostAsync(host);
await app.RunAsync();
