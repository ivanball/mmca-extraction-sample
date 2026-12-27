namespace Contoso.Support.Architecture.Tests;

/// <summary>
/// Declares every framework and module layer assembly for Contoso.Support. The shared architecture
/// rule library (in MMCA.Common.Testing.Architecture) is parameterized by this map, so the layering,
/// module-isolation, and transport-at-edges rules run identically here (ADR-015).
/// </summary>
internal sealed class SupportArchitectureMap : ArchitectureMapBase
{
    public override string RepoToken => "Contoso.Support";

    protected override IEnumerable<LayerRef> DefineLayers() =>
    [
        // Framework (MMCA.Common)
        Framework(Layer.Shared, typeof(MMCA.Common.Shared.Abstractions.Result).Assembly),
        Framework(Layer.Domain, typeof(MMCA.Common.Domain.Entities.BaseEntity<>).Assembly),
        Framework(Layer.Application, typeof(MMCA.Common.Application.Services.Query.EntityQueryService<,,>).Assembly),
        Framework(Layer.Infrastructure, typeof(MMCA.Common.Infrastructure.Persistence.DbContexts.ApplicationDbContext).Assembly),
        Framework(Layer.Api, typeof(MMCA.Common.API.Controllers.ApiControllerBase).Assembly),

        // Orders module
        Module("Orders", Layer.Domain, typeof(Contoso.Support.Orders.Domain.Orders.Order).Assembly),
        Module("Orders", Layer.Application, typeof(Contoso.Support.Orders.Application.ClassReference).Assembly),
        Module("Orders", Layer.Infrastructure, typeof(Contoso.Support.Orders.Infrastructure.AssemblyReference).Assembly),
        Module("Orders", Layer.Shared, typeof(Contoso.Support.Orders.Shared.Orders.OrderDTO).Assembly),
        Module("Orders", Layer.Api, typeof(Contoso.Support.Orders.API.Controllers.OrdersController).Assembly),

        // The Blazor UI. The seed has no module UI library: the order pages live in the UI host, so
        // the host assembly is the module's UI layer. Registering it is what makes the UI layering
        // facts (no UI reference to Domain, Application or Infrastructure) and the state-management
        // convention read real pages instead of an empty set.
        Module("Orders", Layer.Ui, typeof(Contoso.Support.UI.Web.Components.App).Assembly),

        // Identity module (sign-in accounts). No UI layer of its own: the sign-in pages are the
        // framework's, routed by wrappers in the UI host.
        Module("Identity", Layer.Domain, typeof(Contoso.Support.Identity.Domain.Users.User).Assembly),
        Module("Identity", Layer.Application, typeof(Contoso.Support.Identity.Application.Users.Authentication.IdentityAuthenticationService).Assembly),
        Module("Identity", Layer.Infrastructure, typeof(Contoso.Support.Identity.Infrastructure.Persistence.Seeding.FirstAdministratorSeeder).Assembly),
        Module("Identity", Layer.Shared, typeof(Contoso.Support.Identity.Shared.Users.UserRoleName).Assembly),
        Module("Identity", Layer.Api, typeof(Contoso.Support.Identity.API.Controllers.AuthController).Assembly),

        // Billing module
        Module("Billing", Layer.Domain, typeof(Contoso.Support.Billing.Domain.Billing.Invoice).Assembly),
        Module("Billing", Layer.Application, typeof(Contoso.Support.Billing.Application.ClassReference).Assembly),
        Module("Billing", Layer.Infrastructure, typeof(Contoso.Support.Billing.Infrastructure.AssemblyReference).Assembly),
        Module("Billing", Layer.Shared, typeof(Contoso.Support.Billing.Shared.Billing.InvoiceDTO).Assembly),
        Module("Billing", Layer.Api, typeof(Contoso.Support.Billing.API.Controllers.BillingController).Assembly),
    ];
}
