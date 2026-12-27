using FluentValidation;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.Application.Billing.UseCases.Update;

/// <summary>
/// FluentValidation rules for <see cref="InvoiceUpdateRequest"/>, applied by the pipeline's Validating
/// decorator before the transaction opens. They mirror
/// <see cref="Create.InvoiceCreateRequestValidator"/> field for field, because an update that accepted
/// a title a create would have refused would let an aggregate reach a state it could never have been
/// created in.
/// </summary>
/// <remarks>
/// The rules are written against the REQUEST rather than against a command, which is what lets the
/// framework's generic <c>UpdateEntityCommand</c> carry them: <c>AddEntityCrud</c> registers the
/// <c>CommandRequestValidator</c> bridge that unwraps the command and runs this validator on its
/// payload.
/// </remarks>
public sealed class InvoiceUpdateRequestValidator : AbstractValidator<InvoiceUpdateRequest>
{
    public InvoiceUpdateRequestValidator()
    {
        // Report every broken rule rather than stopping at the first, so one ProblemDetails payload
        // carries them all.
        ClassLevelCascadeMode = CascadeMode.Continue;

        RuleFor(x => x.Title).NotEmpty().MaximumLength(InvoiceInvariants.TitleMaxLength);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(InvoiceInvariants.DescriptionMaxLength);
    }
}
