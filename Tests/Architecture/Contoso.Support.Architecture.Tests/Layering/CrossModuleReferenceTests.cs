namespace Contoso.Support.Architecture.Tests.Layering;

/// <summary>
/// Pins every <c>ProjectReference</c> between two different modules, driven by the shared
/// <see cref="CrossModuleReferenceTestsBase"/>. Billing reads one event of Orders; no other module
/// references another.
/// </summary>
public sealed class CrossModuleReferenceTests : CrossModuleReferenceTestsBase
{
    protected override IArchitectureMap Map { get; } = new SupportArchitectureMap();

    protected override string RepoRoot { get; } = ArchitectureMapBase.FindRepoRoot("Contoso.Support.slnx");

    protected override IReadOnlyCollection<string> AllowedCrossModuleReferences =>
    [
        // Billing opens an invoice for every new order; it reads the event, which lives in Orders.Shared.
        "Billing.Application -> Orders.Shared",
    ];
}
