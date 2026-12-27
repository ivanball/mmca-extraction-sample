using FluentValidation;
using Contoso.Support.Orders.Domain.Orders;

namespace Contoso.Support.Orders.Application.Orders.UseCases.Create;

/// <summary>
/// FluentValidation rules for <see cref="OrderCreateRequest"/>, applied by the pipeline's
/// Validating decorator before the transaction opens.
/// </summary>
public sealed class OrderCreateRequestValidator : AbstractValidator<OrderCreateRequest>
{
    public OrderCreateRequestValidator()
    {
        // Report every broken rule rather than stopping at the first, so one ProblemDetails payload
        // carries them all. This is FluentValidation's default, stated rather than assumed: it also
        // keeps this constructor a block body whatever shape the scaffold generates (a validator
        // reduced to one rule would otherwise have to become an expression body, IDE0021).
        ClassLevelCascadeMode = CascadeMode.Continue;

        RuleFor(x => x.Title).NotEmpty().MaximumLength(OrderInvariants.TitleMaxLength);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(OrderInvariants.DescriptionMaxLength);
        RuleFor(x => x.RequesterUserId).GreaterThan(0);
    }
}
