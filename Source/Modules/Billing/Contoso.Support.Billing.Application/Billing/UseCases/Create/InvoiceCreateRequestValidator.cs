using FluentValidation;
using Contoso.Support.Billing.Domain.Billing;

namespace Contoso.Support.Billing.Application.Billing.UseCases.Create;

/// <summary>
/// FluentValidation rules for <see cref="InvoiceCreateRequest"/>, applied by the pipeline's
/// Validating decorator before the transaction opens.
/// </summary>
public sealed class InvoiceCreateRequestValidator : AbstractValidator<InvoiceCreateRequest>
{
    public InvoiceCreateRequestValidator()
    {
        // Report every broken rule rather than stopping at the first, so one ProblemDetails payload
        // carries them all. This is FluentValidation's default, stated rather than assumed: it also
        // keeps this constructor a block body whatever shape the scaffold generates (a validator
        // reduced to one rule would otherwise have to become an expression body, IDE0021).
        ClassLevelCascadeMode = CascadeMode.Continue;

        RuleFor(x => x.Title).NotEmpty().MaximumLength(InvoiceInvariants.TitleMaxLength);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(InvoiceInvariants.DescriptionMaxLength);
        RuleFor(x => x.RequesterUserId).GreaterThan(0);
    }
}
