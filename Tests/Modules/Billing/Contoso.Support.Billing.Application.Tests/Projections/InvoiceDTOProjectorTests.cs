using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using MMCA.Common.Application;
using MMCA.Common.Application.Interfaces.Mapping;
using Contoso.Support.Billing.Application.Billing.DTOs;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.Application.Tests.Projections;

/// <summary>
/// Pins the framework's projection contract: a registered
/// <see cref="IEntityDTOProjector{TEntity, TEntityDTO, TIdentifierType}"/> switches list reads onto
/// server-side projection, so the projected DTO MUST carry the same values the instance mapper
/// produces. The two paths are chosen by registration, not by the caller, so a divergence would make
/// a response depend on whether a projector happened to exist.
/// </summary>
public class InvoiceDTOProjectorTests
{
    [Fact]
    public void Projection_ProducesTheSameDTO_AsTheInstanceMapper()
    {
        var invoice = Invoice.Create(id: null, "Cannot log in", "The login page returns a 500.", requesterUserId: 42).Value!;
        invoice.AddComment(id: null, "Looking into it.", authorUserId: 7);
        invoice.AddComment(id: null, "Fixed in the next release.", authorUserId: 9);

        using var provider = BuildModuleProvider();
        var mapper = provider.GetRequiredService<InvoiceDTOMapper>();
        var projector = provider.GetRequiredService<IEntityDTOProjector<Invoice, InvoiceDTO, InvoiceIdentifierType>>();

        var mapped = mapper.MapToDTO(invoice);
        var projected = projector.ProjectTo(new[] { invoice }.AsQueryable()).Single();

        projected.Should().BeEquivalentTo(
            mapped,
            "a projected read and a mapped read are the same endpoint's response; only the registration differs");
    }

    [Fact]
    public void TheProjector_IsDiscoveredByTheModuleScan_WithNoExplicitRegistration()
    {
        // ScanModuleApplicationServices picks up IEntityDTOProjector implementations beside the DTO
        // mappers, so the module's DependencyInjection stays a scan and never names the projector.
        using var provider = BuildModuleProvider();

        provider.GetService<IEntityDTOProjector<Invoice, InvoiceDTO, InvoiceIdentifierType>>()
            .Should().BeOfType<InvoiceDTOProjector>();
    }

    private static ServiceProvider BuildModuleProvider()
    {
        var services = new ServiceCollection();
        services.ScanModuleApplicationServices<ClassReference>();
        return services.BuildServiceProvider();
    }
}
