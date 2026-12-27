using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using MMCA.Common.Application.Interfaces.Events;
using MMCA.Common.Application.Webhooks;
using Contoso.Support.Billing.Application.Billing.IntegrationEventHandlers;
using Contoso.Support.Billing.Shared.Billing.IntegrationEvents;

namespace Contoso.Support.Billing.Application.Tests.Webhooks;

/// <summary>
/// Pins the module half of the outbound-webhook worked example (item 35): the Application
/// registration publishes the EXISTING <see cref="InvoiceOpenedIntegrationEvent"/> as the webhook event
/// type <c>invoice.opened</c>, with no new event and no change to the module's own handler. The fan-out
/// handler sits beside that handler and is inert in any host that does not also call
/// <c>AddWebhooks(configuration)</c>, so the registration is safe in every module the template
/// generates.
/// </summary>
public sealed class InvoiceWebhookEventTests
{
    private const string WebhookEventType = "invoice.opened";

    [Fact]
    public void AddModuleBillingApplication_RegistersInvoiceOpened_AsInvoiceDotOpened()
    {
        using var provider = BuildRegistrations().BuildServiceProvider();
        var catalog = provider.GetRequiredService<WebhookEventCatalog>();

        catalog.TryGetEventType(typeof(InvoiceOpenedIntegrationEvent), out var eventType).Should().BeTrue(
            "the module publishes its opened event to webhook subscribers");
        eventType.Should().Be(WebhookEventType);
        catalog.Contains(WebhookEventType).Should().BeTrue();
    }

    [Fact]
    public void AddModuleBillingApplication_AddsTheWebhookFanOut_BesideTheModulesOwnHandler()
    {
        var implementations = BuildRegistrations()
            .Where(descriptor => descriptor.ServiceType == typeof(IIntegrationEventHandler<InvoiceOpenedIntegrationEvent>))
            .Select(descriptor => descriptor.ImplementationType)
            .ToList();

        implementations.Should().Contain(
            typeof(InvoiceOpenedHandler),
            "the module's own handler keeps running unchanged");
        implementations.Should().ContainSingle(
            type => type != null && type.IsGenericType && type.Name.StartsWith("WebhookFanOutHandler", StringComparison.Ordinal),
            "exactly one webhook fan-out handler is closed over the event");
    }

    private static ServiceCollection BuildRegistrations()
    {
        var services = new ServiceCollection();
        services.AddModuleBillingApplication();
        return services;
    }
}
