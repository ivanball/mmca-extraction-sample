using MMCA.Common.Testing.Conformance;
using Xunit;

namespace Contoso.Support.UI.Web.Tests.Hosting;

/// <summary>
/// The UI host emits the hardened security response headers, <c>Strict-Transport-Security</c>
/// included, driven by the shared <see cref="SecurityHeadersTestsBase"/>. The UI is the origin a
/// browser actually loads, so it carries its own headers rather than relying on the API host's: a
/// pipeline change that drops <c>UseCommonSecurityHeaders</c> fails here.
/// </summary>
public sealed class SecurityHeadersTests(SupportUiHostApplicationFactory factory)
    : SecurityHeadersTestsBase, IClassFixture<SupportUiHostApplicationFactory>
{
    protected override HttpClient CreateClient() => factory.CreateClient();
}
