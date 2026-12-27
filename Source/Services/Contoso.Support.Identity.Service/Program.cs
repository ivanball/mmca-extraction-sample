using MMCA.Common.API.Authorization;
using MMCA.Common.Application;
using MMCA.Common.Azure;
using MMCA.Common.Infrastructure;
using MMCA.Common.ServiceHost;
using Contoso.Support.Identity.API;
using Contoso.Support.Identity.Shared.Users;

// The Identity module as a process of its own, and the only host that signs tokens. The other hosts
// check a token against the public key this one publishes at /.well-known/jwks.json, so no other host
// ever holds a signing key.
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();

var host = builder.AddMmcaServiceHost(new()
{
    LogFilePath = "logs/IdentityService.txt",
    ModuleAssemblies = [typeof(IdentityModule).Assembly],
    Authentication = ServiceHostAuthentication.TokenIssuer,
    ConfigureConfigurationSources = b => b.AddAzureKeyVaultConfiguration(),
    AfterServiceDefaults = b => b.AddAzureMonitorExporter(),
    ConfigureServices = b =>
    {
        b.Services.AddQueryCaching();

        // The role grants are written into the token, so the host that signs it must know them.
        b.Services.AddPermissions(IdentityPermissions.Grant);
        b.Services.AddAuditTrail(b.Configuration);
        b.Services.AddScheduledJobs(b.Configuration);
        b.Services.AddMultiTenancy(b.Configuration);
    },
    ConfigurePipeline = (pipeline, moduleHost) => pipeline
        .Register(moduleHost.RegisterModules)
        .Register(services => services.AddBrokerMessaging(builder.Configuration)),
});

var app = builder.Build();
await app.UseMmcaServiceHostAsync(host);
await app.RunAsync();
