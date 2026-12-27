using Microsoft.Extensions.DependencyInjection;
using Contoso.Support.Billing.Application;
using Contoso.Support.Billing.Infrastructure;

namespace Contoso.Support.Billing.API;

/// <summary>
/// Composes the Billing module across its Application and Infrastructure layers. The API layer itself
/// registers nothing: its controllers are discovered by MVC.
/// </summary>
public static class DependencyInjection
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddBillingModule()
        {
            services.AddModuleBillingApplication();
            services.AddModuleBillingInfrastructure();

            return services;
        }
    }
}
