using System.Text.RegularExpressions;

namespace Contoso.Support.Architecture.Tests.Identity;

/// <summary>
/// The Identity service's sign-in wiring, read from its <c>Program.cs</c> with its code notes removed, so
/// no host starts: it is the token issuer, so it validates its own tokens through the framework's
/// authentication instead of a bare scheme, contributes the Identity role grants through <c>AddPermissions(IdentityPermissions.Grant)</c>,
/// and loads the Identity module. The end-to-end tier proves the same wiring
/// end to end (a token is accepted, a missing one gets 401).
/// </summary>
public sealed partial class SignInHostWiringTests
{
    private static readonly string ProgramFile = Path.Combine(
        ArchitectureMapBase.FindRepoRoot("Contoso.Support.slnx"), "Source", "Services", "Contoso.Support.Identity.Service", "Program.cs");

    [Fact]
    public void IdentityHost_ValidatesItsOwnTokens_ThroughTheFrameworkAuthentication() =>
        Code().Should().MatchRegex(
            @"Authentication\s*=\s*ServiceHostAuthentication\.TokenIssuer\b",
            "the host that signs the tokens validates them with its own Jwt settings; the other shape reads them from an issuer");

    [Fact]
    public void IdentityHost_NoLongerRegistersTheBareScheme() =>
        BareAuthentication.IsMatch(Code()).Should().BeFalse(
            "a bare AddAuthentication() registers no scheme that can read a bearer token, so every signed call would be refused");

    [Fact]
    public void IdentityHost_ContributesTheIdentityRoleGrants() =>
        Code().Should().MatchRegex(
            @"AddPermissions\(\s*IdentityPermissions\.Grant\s*\)",
            "without the grants an Administrator's token carries no audit:view or webhooks:manage");

    [Fact]
    public void IdentityHost_LoadsTheIdentityModule() =>
        Code().Should().MatchRegex(@"typeof\(\s*(\w+\.)*IdentityModule\s*\)\.Assembly", "ModuleLoader discovers a module only in the assemblies the host hands it");

    private static string Code()
    {
        File.Exists(ProgramFile).Should().BeTrue($"the Identity service's entry point is read from {ProgramFile}");
        var text = File.ReadAllText(ProgramFile);
        return LineNote.Replace(BlockNote.Replace(text, string.Empty), string.Empty);
    }

    [GeneratedRegex(@"\.AddAuthentication\(\s*\)", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex BareAuthentication { get; }

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex BlockNote { get; }

    [GeneratedRegex(@"//[^\r\n]*", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LineNote { get; }
}
