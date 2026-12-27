using System.Net;
using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using MMCA.Common.Testing.Fixtures;
using Testcontainers.MsSql;
using Testcontainers.RabbitMq;

namespace Contoso.Support.Extraction.Tests.Infrastructure;

/// <summary>
/// The whole application the way step 4 leaves it: SQL Server and RabbitMQ in containers, and the Identity
/// service, the Orders service, the host that still runs Billing and the gateway as four processes. It
/// passes each host the settings the AppHost passes it, with ports, keys and passwords made for this run.
/// <para>
/// The tests know one address, the gateway's. They call it the way the UI host does, presenting the
/// secret the two share, because the gateway believes a tenant header from no one else.
/// </para>
/// </summary>
public sealed class SplitAppFixture : IIntegrationTestFixture, IAsyncLifetime
{
    /// <summary>The first sample tenant, which shares the Orders database.</summary>
    public const string FirstTenant = "acme";

    /// <summary>
    /// The second sample tenant. The Orders service's settings give it a database of its own; here that is
    /// pointed at the shared one, so only the tenant filter separates the rows. A test over two databases
    /// would pass with the filter switched off.
    /// </summary>
    public const string SecondTenant = "globex";

    /// <summary>The tenant the first administrator is created in.</summary>
    public const string AdministratorTenant = FirstTenant;

    /// <summary>The header the shared secret travels in (GatewayRateLimiting:TrustedCallerHeaderName).</summary>
    public const string TrustedCallerHeader = "X-Internal-Caller-Key";

    private const string OrdersDatabase = "Support_Orders";

    private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(3);

    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    private readonly RabbitMqContainer _broker = new RabbitMqBuilder("rabbitmq:4.2").Build();

    private readonly List<HostProcess> _hosts = [];

    private readonly string _trustedCallerSecret = NewSecret();

    /// <summary>Gets the first administrator's email.</summary>
    public string AdministratorEmail { get; } = "first-admin-" + Guid.NewGuid().ToString("N") + "@example.test";

    /// <summary>Gets the first administrator's password: generated for this run, never a literal.</summary>
    public string AdministratorPassword { get; } = "Aa1!" + NewSecret()[..24];

    internal HostProcess Gateway { get; private set; } = null!;

    internal HostProcess Identity { get; private set; } = null!;

    internal HostProcess Orders { get; private set; } = null!;

    internal HostProcess Web { get; private set; } = null!;

    /// <summary>A client of the gateway that holds the shared secret, as the UI host does.</summary>
    /// <returns>The client.</returns>
    public HttpClient CreateClient()
    {
        var client = CreateStrangerClient();
        client.DefaultRequestHeaders.Add(TrustedCallerHeader, _trustedCallerSecret);
        return client;
    }

    /// <summary>A client of the gateway that does not hold the secret: anyone on the network.</summary>
    /// <returns>The client.</returns>
    public HttpClient CreateStrangerClient() => new() { BaseAddress = Gateway.Address, Timeout = TimeSpan.FromSeconds(30) };

    /// <summary>
    /// Removes the orders of earlier tests, because some tests compare the whole list. Accounts and
    /// invoices stay: each test registers its own members and looks for its own invoice.
    /// </summary>
    /// <returns>A task that completes when the orders are gone.</returns>
    public Task ResetDatabaseAsync() =>
        ExecuteAsync(OrdersDatabase, "DELETE FROM [Orders].[OrderComment]; DELETE FROM [Orders].[Order];");

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_sql.StartAsync(), _broker.StartAsync());

        Uri identity = HostProcess.FreeAddress(), orders = HostProcess.FreeAddress(), web = HostProcess.FreeAddress(), gateway = HostProcess.FreeAddress();
        var issuer = gateway.GetLeftPart(UriPartial.Authority);

        Gateway = Start("Source/Hosts/Contoso.Support.Gateway", gateway, HttpVersion.Version11, new()
        {
            ["GatewayRateLimiting__TrustedCallerSecret"] = _trustedCallerSecret,
            ["services__identity__http__0"] = identity.GetLeftPart(UriPartial.Authority),
            ["services__orders__http__0"] = orders.GetLeftPart(UriPartial.Authority),
            ["services__web__http__0"] = web.GetLeftPart(UriPartial.Authority),
        });

        using var tokenKeys = RSA.Create(3072);
        var publicKey = tokenKeys.ExportSubjectPublicKeyInfoPem();
        var signingKey = NewSecret();

        Identity = Start("Source/Services/Contoso.Support.Identity.Service", identity, HttpVersion.Version20, new(Shared(signingKey))
        {
            ["DataSources__Identity__SQLServerConnectionString"] = ConnectionString("Support_Identity"),
            ["Jwt__Issuer"] = issuer,
            ["Jwt__RsaPrivateKeyPem"] = tokenKeys.ExportPkcs8PrivateKeyPem(),
            ["Jwt__RsaPublicKeyPem"] = publicKey,
            ["Jwks__RsaPublicKeyPem"] = publicKey,
            ["FirstAdministrator__Email"] = AdministratorEmail,
            ["FirstAdministrator__Name"] = "First Administrator",
            ["FirstAdministrator__Password"] = AdministratorPassword,
            ["FirstAdministrator__Tenant"] = AdministratorTenant,

            // Every test registers from one address; these two limits are per address.
            ["LoginProtection__MaxRegistrationsPerIpPerHour"] = "1000",
            ["RateLimiting__AuthIpPermitLimit"] = "1000",
        });
        await Identity.WaitUntilHealthyAsync("/health/ready", StartTimeout);

        Orders = Start("Source/Services/Contoso.Support.Orders.Service", orders, HttpVersion.Version20, new(ReadsTokensFrom(issuer, signingKey))
        {
            ["DataSources__Orders__SQLServerConnectionString"] = ConnectionString(OrdersDatabase),
            [$"Tenancy__Tenants__{SecondTenant}__DataSources__Default__SQLServerConnectionString"] = ConnectionString(OrdersDatabase),
        });
        Web = Start("Source/Hosts/Contoso.Support.Web", web, HttpVersion.Version11, new(ReadsTokensFrom(issuer, signingKey))
        {
            ["DataSources__Billing__SQLServerConnectionString"] = ConnectionString("Support_Billing"),
        });
        await Orders.WaitUntilHealthyAsync("/health/ready", StartTimeout);
        await Web.WaitUntilHealthyAsync("/health/ready", StartTimeout);
        await Gateway.WaitUntilHealthyAsync("/health/ready", StartTimeout);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var host in _hosts)
        {
            await host.DisposeAsync();
        }

        await _broker.DisposeAsync();
        await _sql.DisposeAsync();
    }

    /// <summary>Reads one number from one of the databases.</summary>
    /// <param name="database">The database.</param>
    /// <param name="sql">The query.</param>
    /// <returns>The number.</returns>
    internal async Task<int> CountAsync(string database, string sql)
    {
        await using var connection = new SqlConnection(ConnectionString(database));
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Every query is a constant of the test that runs it.
        command.CommandText = sql;
#pragma warning restore CA2100
        return (int)(await command.ExecuteScalarAsync())!;
    }

    private static string NewSecret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    private HostProcess Start(string projectDirectory, Uri address, Version httpVersion, Dictionary<string, string> settings)
    {
        var host = HostProcess.Start(projectDirectory, address, httpVersion, settings);
        _hosts.Add(host);
        return host;
    }

    private Dictionary<string, string> Shared(string signingKey) => new(StringComparer.Ordinal)
    {
        ["MessageBus__Provider"] = "RabbitMq",
        ["ConnectionStrings__rabbitmq"] = _broker.GetConnectionString(),
        ["MessageBus__OriginSigning__Keys__run"] = signingKey,
        ["MessageBus__OriginSigning__CurrentKeyId"] = "run",
        ["MessageBus__OriginSigning__Mode"] = "Enforce",
        ["MessageBus__OriginSigning__EnforceAfterUtc"] = "2026-01-01T00:00:00Z",
    };

    private Dictionary<string, string> ReadsTokensFrom(string issuer, string signingKey) => new(Shared(signingKey), StringComparer.Ordinal)
    {
        ["Authentication__JwtBearer__Authority"] = issuer,

        // The gateway has no certificate here. A deployment keeps HTTPS on.
        ["Authentication__JwtBearer__RequireHttpsMetadata"] = "false",
    };

    private string ConnectionString(string database) => new SqlConnectionStringBuilder(_sql.GetConnectionString())
    {
        InitialCatalog = database,
        TrustServerCertificate = true,
    }.ConnectionString;

    private async Task ExecuteAsync(string database, string sql)
    {
        await using var connection = new SqlConnection(ConnectionString(database));
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Every statement is a constant of this class.
        command.CommandText = sql;
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync();
    }
}
