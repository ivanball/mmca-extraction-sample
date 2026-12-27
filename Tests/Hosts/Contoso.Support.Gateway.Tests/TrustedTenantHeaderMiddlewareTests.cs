using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using MMCA.Common.Aspire.Gateway;

namespace Contoso.Support.Gateway.Tests;

/// <summary>
/// Only the host that holds the shared secret may name a tenant: the header survives beside the right
/// secret, and is gone in every other case.
/// </summary>
public sealed class TrustedTenantHeaderMiddlewareTests
{
    private const string Secret = "a-made-up-secret-for-this-test-only-0123456789";

    [Fact]
    public async Task TheHeader_IsKept_BesideTheRightSecret() =>
        (await TenantAfterAsync(Secret, Secret)).Should().Be("acme");

    [Theory]
    [InlineData(Secret, null)]
    [InlineData(Secret, "")]
    [InlineData(Secret, "a-made-up-secret-for-this-test-only-012345678X")]
    [InlineData(null, null)]
    [InlineData("", "")]
    public async Task TheHeader_IsRemoved_Otherwise(string? configured, string? presented) =>
        (await TenantAfterAsync(configured, presented)).Should().BeEmpty();

    private static async Task<string> TenantAfterAsync(string? configured, string? presented)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Tenant-Id"] = "acme";
        if (presented is not null)
        {
            context.Request.Headers["X-Internal-Caller-Key"] = presented;
        }

        var middleware = new TrustedTenantHeaderMiddleware(
            _ => Task.CompletedTask,
            Options.Create(new GatewayRateLimitingSettings { TrustedCallerSecret = configured }),
            new ConfigurationBuilder().Build());
        await middleware.InvokeAsync(context);

        return context.Request.Headers["X-Tenant-Id"].ToString();
    }
}
