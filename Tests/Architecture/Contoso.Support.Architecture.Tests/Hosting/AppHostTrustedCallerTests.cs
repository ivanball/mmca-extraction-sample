using System.Text.RegularExpressions;
using MMCA.Common.Aspire.Gateway;

namespace Contoso.Support.Architecture.Tests.Hosting;

/// <summary>
/// Pins the trusted-caller secret in the AppHost, read from its source text so no orchestrator starts:
/// the gateway meters anonymous requests per client address and the UI host calls it from one address for
/// every visitor, so the gateway counts those calls per visitor, and believes the tenant they name, only
/// when both hosts hold the SAME secret under the key the framework settings bind, and the secret comes from a generated,
/// persisted parameter rather than a literal.
/// </summary>
/// <remarks>
/// The environment names are derived from the framework's settings types, so a renamed section or
/// property fails here instead of silently leaving every visitor in one window. A solution scaffolded
/// without an orchestration project has no AppHost to read, so the facts skip with that reason there.
/// </remarks>
public sealed class AppHostTrustedCallerTests
{
    private static readonly string Variable =
        $"{GatewayRateLimitingSettings.SectionName}__{nameof(GatewayRateLimitingSettings.TrustedCallerSecret)}";

    [Fact]
    public void AppHost_HandsTheGatewayAndTheUi_TheSameGeneratedSecret()
    {
        var source = AppHostSource();

        var values = EnvironmentValues(source, Variable);

        values.Should().HaveCount(2, "the gateway checks {0} and the UI host presents it", Variable);
        values.Distinct(StringComparer.Ordinal).Should().ContainSingle("the gateway compares the value the UI presents with its own, so both must be one parameter");
        var apiValue = values[0];
        apiValue.Should().NotStartWith("\"", "a shared secret is never a literal in source; pass the generated parameter");

        Regex.IsMatch(
            source,
            $@"var\s+{Regex.Escape(apiValue)}\s*=\s*builder\.AddParameter\([^;]*new\s+GenerateParameterDefault[^;]*secret:\s*true[^;]*persist:\s*true",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(1))
            .Should().BeTrue(
                "the secret '{0}' must be a generated secret parameter persisted to user secrets, so it survives a restart and is never typed by hand",
                apiValue);
    }

    [Fact]
    public void AppHost_GivesTheSecret_ToTheGatewayAndToTheUi()
    {
        var source = AppHostSource();
        var uiResource = source.IndexOf("AddDotnetProject(\"ui\"", StringComparison.Ordinal);

        uiResource.Should().BePositive("the AppHost declares the Blazor UI resource");
        source.Should().Contain($"gateway.WithEnvironment(\"{Variable}\"", "the gateway is the host that checks it");
        source.LastIndexOf($"\"{Variable}\"", StringComparison.Ordinal).Should().BeGreaterThan(
            uiResource,
            "the UI host is the one that presents it");
    }

    private static List<string> EnvironmentValues(string source, string variable)
    {
        var matches = Regex.Matches(
            source,
            $@"""{Regex.Escape(variable)}"",\s*(?<value>[^)]+)\)",
            RegexOptions.None,
            TimeSpan.FromSeconds(1));
        return [.. matches.Select(match => match.Groups["value"].Value.Trim())];
    }

    private static string AppHostSource()
    {
        var hosting = Path.Combine(ArchitectureMapBase.FindRepoRoot("Contoso.Support.slnx"), "Source", "Hosting");
        var appHost = Directory.Exists(hosting)
            ? Directory.GetFiles(hosting, "Program.cs", SearchOption.AllDirectories)
                .SingleOrDefault(path => Path.GetFileName(Path.GetDirectoryName(path))!.EndsWith(".AppHost", StringComparison.Ordinal))
            : null;

        Assert.SkipWhen(appHost is null, "This solution has no AppHost (scaffolded without orchestration), so there is no local secret to hand out.");

        return File.ReadAllText(appHost!);
    }
}
