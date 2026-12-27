namespace Contoso.Support.Architecture.Tests.Security;

/// <summary>
/// Read-scope declaration gate (<see cref="EntityReadScopeDeclarationTestsBase"/>, MMCA.Common 1.342.0):
/// every entity controller says who may read its rows, because the inherited reads and the built-in
/// update and delete all follow <c>GetReadSpecificationAsync</c>, which scopes nothing by default. It
/// scans the same API assembly <see cref="AnonymousEndpointTests"/> does.
/// </summary>
/// <remarks>
/// <c>OrdersController</c> is the one entity controller (audit history and webhook subscriptions are
/// built on other bases), and it is a reviewed entry: the orders are the shared queue, not per-user
/// rows, so every caller the controller admits may read every order of its tenant, and the tenant is
/// the EF query filter rather than a specification. The same reason is why it opts in to the unscoped
/// export (<c>OrdersExportScopeTests</c>). Once orders gain per-caller rows (an issuer, an owner),
/// register an <c>IEntityScopeProvider</c> for the entity, which scopes the reads, the export and every
/// write handler at once, and revisit this entry and the export opt-in together.
/// </remarks>
public sealed class EntityReadScopeDeclarationTests : EntityReadScopeDeclarationTestsBase
{
    protected override IReadOnlyCollection<Assembly> TargetAssemblies =>
    [
        typeof(Contoso.Support.Orders.API.Controllers.OrdersController).Assembly,
    ];

    protected override IReadOnlyCollection<string> ReviewedUnscopedControllers =>
    [
        "Contoso.Support.Orders.API.Controllers.OrdersController",
    ];

    protected override int MinimumScannedControllers => 1;
}
