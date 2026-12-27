using AwesomeAssertions;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using MMCA.Common.Application.Interfaces.Mapping;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Application.UseCases.Crud;
using MMCA.Common.Application.Validation;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Application.Billing.UseCases.Create;
using Contoso.Support.Billing.Application.Billing.UseCases.Delete;
using Contoso.Support.Billing.Application.Billing.UseCases.Update;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.Application.Tests;

/// <summary>
/// Pins the generic write-side wiring for the Invoice aggregate. Every assertion here guards a
/// registration that is invisible to a compiler and only surfaces at host start-up or, worse, on the
/// first request that needs it.
/// </summary>
public sealed class BillingCrudRegistrationTests
{
    private static readonly ServiceCollection Registrations = BuildRegistrations();

    /// <summary>
    /// <c>AddEntityCrud</c> closes the framework's update handler over the module's own types, so the
    /// controller can inject one command handler and the module writes no update handler of its own
    /// beyond the eager-load subclass asserted below.
    /// </summary>
    [Fact]
    public void AddEntityCrud_Registers_TheGenericUpdateHandler() =>
        Registrations.Should().Contain(d => d.ServiceType == typeof(
            ICommandHandler<UpdateEntityCommand<Invoice, InvoiceUpdateRequest, InvoiceIdentifierType>, Result<InvoiceDTO>>));

    /// <inheritdoc cref="AddEntityCrud_Registers_TheGenericUpdateHandler"/>
    [Fact]
    public void AddEntityCrud_Registers_TheGenericDeleteHandler() =>
        Registrations.Should().Contain(d => d.ServiceType == typeof(
            ICommandHandler<DeleteEntityCommand<Invoice, InvoiceIdentifierType>, Result>));

    /// <summary>
    /// The applier is what keeps the field names out of the framework handler, and it is picked up by
    /// the module scan rather than registered by hand: a renamed or moved applier would leave the
    /// update verb resolving to nothing.
    /// </summary>
    [Fact]
    public void ModuleScan_Registers_TheUpdateApplier() =>
        Registrations.Should().Contain(d => d.ServiceType == typeof(
            IEntityUpdateApplier<Invoice, InvoiceUpdateRequest, InvoiceIdentifierType>));

    /// <summary>
    /// The module scan's bridge only sees commands declared in the module assembly, and the generic
    /// update command is declared in MMCA.Common, so <c>AddEntityCrud</c> registers the bridge for
    /// that closed command itself. Without it the validating decorator would find no validator and
    /// <see cref="InvoiceUpdateRequestValidator"/> would silently stop running.
    /// </summary>
    [Fact]
    public void AddEntityCrud_Registers_TheUpdateRequestValidatorBridge() =>
        Registrations.Should().Contain(d =>
            d.ServiceType == typeof(IValidator<UpdateEntityCommand<Invoice, InvoiceUpdateRequest, InvoiceIdentifierType>>)
            && d.ImplementationType != null
            && d.ImplementationType.IsGenericType
            && d.ImplementationType.GetGenericTypeDefinition() == typeof(CommandRequestValidator<,>));

    /// <summary>
    /// The module's own create handler (the one that publishes the integration event after the
    /// commit) keeps the create verb. The scan appends it and <c>AddEntityCrud</c> only
    /// <c>TryAdd</c>s the generic one, so it wins in either call order; what would lose it is a hand
    /// registration made with <c>TryAdd</c> after <c>AddEntityCrud</c>. The assertion reads the LAST
    /// descriptor for the service type, because that is the one the container resolves: a
    /// registration that is merely present can still be shadowed by a later one.
    /// </summary>
    [Fact]
    public void AddEntityCrud_DoesNotDisplace_TheModulesOwnCreateHandler() =>
        Registrations.Last(d => d.ServiceType == typeof(ICommandHandler<InvoiceCreateRequest, Result<InvoiceDTO>>))
            .ImplementationType.Should().Be<CreateInvoiceHandler>();

    /// <summary>
    /// The delete verb deliberately does NOT go through the framework's generic handler, which
    /// <c>AddEntityCrud</c> registers too: the controller sends the module's own
    /// <see cref="DeleteInvoiceCommand"/>, and the hand-written <see cref="DeleteInvoiceHandler"/> that
    /// answers it loads the children so <c>Delete()</c> can cascade to them. Exactly one registration,
    /// so a second handler for the same command cannot silently take the verb over.
    /// <see cref="Deletion.DeleteInvoiceCascadeTests"/> pins what that handler does.
    /// </summary>
    [Fact]
    public void ModuleScan_Registers_TheHandWrittenDeleteHandler() =>
        Registrations.Where(d => d.ServiceType == typeof(ICommandHandler<DeleteInvoiceCommand, Result>))
            .Should().ContainSingle()
            .Which.ImplementationType.Should().Be<DeleteInvoiceHandler>();

    /// <summary>
    /// Same rule, for the update verb: the DTO a invoice update answers with carries the comments, so
    /// the module subclasses the framework handler to declare the eager load. The scan appends that
    /// subclass, so it is the effective registration whichever of the scan and <c>AddEntityCrud</c>
    /// runs first; the assertion reads the last descriptor, the one the container resolves.
    /// </summary>
    [Fact]
    public void AddEntityCrud_DoesNotDisplace_TheModulesOwnUpdateHandler() =>
        Registrations.Last(d => d.ServiceType == typeof(
                ICommandHandler<UpdateEntityCommand<Invoice, InvoiceUpdateRequest, InvoiceIdentifierType>, Result<InvoiceDTO>>))
            .ImplementationType.Should().Be<InvoiceUpdateHandler>();

    private static ServiceCollection BuildRegistrations()
    {
        var services = new ServiceCollection();
        services.AddModuleBillingApplication();
        return services;
    }
}
