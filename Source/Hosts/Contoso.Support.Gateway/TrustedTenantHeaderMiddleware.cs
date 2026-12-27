using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using MMCA.Common.Aspire.Gateway;

namespace Contoso.Support.Gateway;

/// <summary>
/// Decides who may name a tenant. A signed-in call carries its tenant inside the token. Signing in and
/// registering happen before there is a token, so there the tenant can only come from a header, and a
/// header is something any client can write. This middleware keeps the header when the request also
/// presents the secret this gateway shares with the UI host, and removes it from every other request.
/// <para>
/// The framework's gateway removes the header from every request unless
/// <c>MmcaGateway:ForwardTenantHeader</c> says that a trusted edge owns it. This is that edge, which is
/// why the setting is on in this host and must not be on without this middleware.
/// </para>
/// </summary>
/// <param name="next">The next middleware.</param>
/// <param name="settings">The settings that hold the shared secret and the name of its header.</param>
/// <param name="configuration">Names the tenant header, as in every other host.</param>
public sealed class TrustedTenantHeaderMiddleware(
    RequestDelegate next,
    IOptions<GatewayRateLimitingSettings> settings,
    IConfiguration configuration)
{
    private readonly string _tenantHeader = configuration["Tenancy:HeaderName"] ?? "X-Tenant-Id";

    /// <summary>Removes the tenant header unless the caller proves it is the UI host.</summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes with the request.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!IsTrusted(context.Request, settings.Value))
        {
            context.Request.Headers.Remove(_tenantHeader);
        }

        return next(context);
    }

    private static bool IsTrusted(HttpRequest request, GatewayRateLimitingSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.TrustedCallerSecret))
        {
            return false;
        }

        var presented = request.Headers[settings.TrustedCallerHeaderName];
        return presented.Count == 1
            && CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(presented[0] ?? string.Empty),
                Encoding.UTF8.GetBytes(settings.TrustedCallerSecret));
    }
}
