using MMCA.Common.Aspire;
using MMCA.Common.Aspire.Gateway;
using MMCA.Common.Aspire.Security;
using MMCA.Common.Azure;
using MMCA.Common.Gateway;
using Contoso.Support.Gateway;

// The one address every client uses. It forwards requests and does nothing else: no database, no
// module, no controller. Which host answers which path is in the ReverseProxy section of appsettings.json.
var builder = WebApplication.CreateBuilder(args);

builder.AddAzureKeyVaultConfiguration();
builder.AddServiceDefaults();
builder.AddAzureMonitorExporter();

builder.Services.AddCommonSecurityHeaders(builder.Configuration);
builder.Services.AddCommonGatewayCors(builder.Configuration, builder.Environment);
builder.Services.AddGatewayRateLimiting(builder.Configuration);
builder.Services.AddGatewayDownstreamHealthChecks("identity", "orders", "web");

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddMmcaGateway(builder.Configuration)
    .AddServiceDiscoveryDestinationResolver();

var app = builder.Build();

app.UseCommonForwardedHeaders();
app.UseGatewayCorrelation();
app.UseCommonSecurityHeaders();
app.MapDefaultEndpoints();
app.UseCors();
app.UseGatewayRateLimiting();
app.UseMiddleware<TrustedTenantHeaderMiddleware>();
app.MapReverseProxy();

await app.RunAsync();
