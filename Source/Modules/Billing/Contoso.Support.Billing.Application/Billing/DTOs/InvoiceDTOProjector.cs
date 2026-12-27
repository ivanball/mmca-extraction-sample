using MMCA.Common.Application.Interfaces.Mapping;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;
using Riok.Mapperly.Abstractions;

namespace Contoso.Support.Billing.Application.Billing.DTOs;

/// <summary>
/// Mapperly-generated server-side projection from <see cref="Invoice"/> to <see cref="InvoiceDTO"/>,
/// and the module's <see cref="IEntityDTOProjector{TEntity, TEntityDTO, TIdentifierType}"/> in one
/// type: the class is itself the Mapperly mapper, and <see cref="ProjectTo"/> is the generated
/// projection. It needs no hand-written registration: the module's
/// <c>ScanModuleApplicationServices&lt;ClassReference&gt;()</c> scan picks up
/// <c>IEntityDTOProjector</c> implementations beside the DTO mappers, which is what switches the
/// query service's list reads from materialize-then-map onto projection pushdown. Kept in its own
/// file rather than beside <see cref="InvoiceDTOMapper"/>, so each Mapperly class declares exactly
/// one mapping entry point.
/// </summary>
/// <remarks>
/// A projection is an expression tree the database provider has to translate, so it cannot call an
/// instance sub-mapper: there is no <c>[UseMapper]</c> here.
/// The children are projected inline by Mapperly's nested projection instead, while the instance
/// mapper keeps delegating to <see cref="InvoiceCommentDTOMapper"/>.
/// A test pins the projected values to the instance mapper's.
/// </remarks>
[Mapper]
public sealed partial class InvoiceDTOProjector
    : IEntityDTOProjector<Invoice, InvoiceDTO, InvoiceIdentifierType>
{
    /// <inheritdoc />
    public partial IQueryable<InvoiceDTO> ProjectTo(IQueryable<Invoice> source);

    // The lifecycle member becomes the wire enum. Mapperly picks this user mapping up by its
    // signature and inlines its expression body into the projection, and the provider evaluates it on
    // the client in the final projection, after reading the status column through its converter.
    // Internal rather than private: once inlined, nothing calls the method itself, and an unused
    // private member is an analyzer error.
    internal static InvoiceStatus MapStatus(InvoiceLifecycle status) => status.ToContract();
}
