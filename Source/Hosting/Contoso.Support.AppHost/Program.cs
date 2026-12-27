// Aspire AppHost: starts the whole application on one machine. A database per host, one broker, the two
// services, what is left of the monolith (web), the gateway and the Blazor UI.
//
//   browser -> ui -> gateway -> identity (accounts, sign-in)      -> Support_Identity
//                            -> orders   (the extracted module)   -> Support_Orders
//                            -> web      (Billing, the remainder) -> Support_Billing
//   orders -> rabbitmq -> web: a new order opens an invoice
using System.Security.Cryptography;
using MMCA.Common.Aspire.Hosting;

var builder = DistributedApplication.CreateBuilder(args);

// One SQL Server container with a database per host. No host is given another host's connection string.
var sql = builder.AddSqlServer("sql")
    .WithLifetime(ContainerLifetime.Persistent);

var identityDb = sql.AddDatabase("support-identity", "Support_Identity");
var ordersDb = sql.AddDatabase("support-orders", "Support_Orders");
var billingDb = sql.AddDatabase("support-billing", "Support_Billing");

// Two tenants show the two isolation modes the framework supports at once: "acme" shares the Orders
// database and is separated by its TenantId, "globex" has an Orders database of its own.
var globexOrdersDb = sql.AddDatabase("support-orders-globex", "Support_Orders_Globex");

var broker = builder.AddMessageBroker()
    .WithLifetime(ContainerLifetime.Persistent);

// The two services speak HTTP/2 only, so they are probed with WithH2cHealthCheck: an ordinary HTTP/1.1
// probe would be refused.
var identity = builder.AddDotnetProject(
        "identity",
        "../../Services/Contoso.Support.Identity.Service/Contoso.Support.Identity.Service.csproj",
        options => options.LaunchProfileName = "https")
    .WithSQLServerDataSource(identityDb, "Identity")
    .WithBroker(broker)
    .WithH2cHealthCheck();

var orders = builder.AddDotnetProject(
        "orders",
        "../../Services/Contoso.Support.Orders.Service/Contoso.Support.Orders.Service.csproj",
        options => options.LaunchProfileName = "https")
    .WithSQLServerDataSource(ordersDb, "Orders")
    .WithEnvironment(
        "Tenancy__Tenants__globex__DataSources__Default__SQLServerConnectionString",
        globexOrdersDb.Resource.ConnectionStringExpression)
    .WaitFor(globexOrdersDb)
    .WithBroker(broker)
    .WithH2cHealthCheck();

// Probed on /alive, not /health/ready: readiness waits for the issuer's public key, which this host reads
// through the gateway, and the gateway waits for this host.
var web = builder.AddDotnetProject("web", "../../Hosts/Contoso.Support.Web/Contoso.Support.Web.csproj")
    .WithSQLServerDataSource(billingDb, "Billing")
    .WithBroker(broker)
    .WithHttpHealthCheck("/alive");

// Waits for the three hosts and takes port 6001.
var gateway = builder.AddDotnetProject(
        "gateway",
        "../../Hosts/Contoso.Support.Gateway/Contoso.Support.Gateway.csproj",
        options => options.LaunchProfileName = "https")
    .WithMmcaGateway(6001, identity, orders, web);

// The issuer written into every token is the gateway's address, and the other hosts read the public key
// from there. Asking the Identity service directly fails: it refuses the HTTP/1.1 call the key is read with.
identity.WithIssuer(gateway);
orders.WithJwksDiscovery(identity, gateway);
web.WithJwksDiscovery(identity, gateway);

// Origin signing (MMCA.Common 1.343.0). Every outbox row and broker message carries the user, roles,
// permissions and tenant of the request that wrote it, and the receiving host restores them before the
// handler runs. Signing means nobody who can reach the broker can pick a user or a tenant. The hosts
// exchange messages, so they share one key: a generated secret parameter persisted to this AppHost's user
// secrets. A deployment brings its own from its secret store.
var originSigningKey = builder.AddParameter(
    "origin-signing-key",
    new GenerateParameterDefault { MinLength = 64, Special = false },
    secret: true,
    persist: true);

foreach (var host in new[] { identity, orders, web })
{
    host
        .WithEnvironment("MessageBus__OriginSigning__Keys__local", originSigningKey)
        .WithEnvironment("MessageBus__OriginSigning__CurrentKeyId", "local")
        .WithEnvironment("MessageBus__OriginSigning__Mode", "Enforce")
        .WithEnvironment("MessageBus__OriginSigning__EnforceAfterUtc", "2026-12-12T18:00:00Z");
}

// One secret shared by the gateway and the UI host. The gateway uses it for two things: to count
// anonymous requests per visitor although the UI calls from one address, and to believe the tenant the UI
// names for a visitor who has not signed in yet. Generated and persisted like the signing key above.
var trustedCallerSecret = builder.AddParameter(
    "trusted-caller-secret",
    new GenerateParameterDefault { MinLength = 64, Special = false },
    secret: true,
    persist: true);

gateway.WithEnvironment("GatewayRateLimiting__TrustedCallerSecret", trustedCallerSecret);

// Sign-in. The Identity service signs tokens with the private half of an RSA key pair and publishes the
// public half; no other host is given either. The pair is made here on every start, so an access token
// from an earlier run stops working and the UI asks for a new one. A deployment keeps its pair in a
// secret store.
using var tokenKeys = RSA.Create(3072);
var tokenPrivateKeyPem = tokenKeys.ExportPkcs8PrivateKeyPem();
var tokenPublicKeyPem = tokenKeys.ExportSubjectPublicKeyInfoPem();
var tokenPrivateKey = builder.AddParameter("jwt-private-key", () => tokenPrivateKeyPem, secret: true);

// The first administrator, created at start-up with a generated password; read it from the parameters in
// the dashboard to sign in. The email and the name are no secrets: they come from this AppHost's own
// configuration, with an example value for a developer who set none.
var firstAdministratorPassword = builder.AddParameter(
    "first-administrator-password",
    new GenerateParameterDefault { MinLength = 24, MinUpper = 2, MinLower = 2, MinNumeric = 2, MinSpecial = 2 },
    secret: true,
    persist: true);

identity
    .WithEnvironment("Jwt__RsaPrivateKeyPem", tokenPrivateKey)
    .WithEnvironment("Jwt__RsaPublicKeyPem", tokenPublicKeyPem)
    .WithEnvironment("Jwks__RsaPublicKeyPem", tokenPublicKeyPem)
    .WithEnvironment("FirstAdministrator__Email", builder.Configuration["FirstAdministrator:Email"] ?? "admin@acme.example")
    .WithEnvironment("FirstAdministrator__Name", builder.Configuration["FirstAdministrator:Name"] ?? "Acme Administrator")
    .WithEnvironment("FirstAdministrator__Tenant", "acme")
    .WithEnvironment("FirstAdministrator__Password", firstAdministratorPassword);

// Blazor Server UI. It knows one address, the gateway's.
builder.AddDotnetProject("ui", "../../Hosts/UI/Contoso.Support.UI.Web/Contoso.Support.UI.Web.csproj")
    .WithReference(gateway)
    .WaitFor(gateway)
    .WithEnvironment("GatewayRateLimiting__TrustedCallerSecret", trustedCallerSecret)
    .WithExternalHttpEndpoints();

await builder.Build().RunAsync();
