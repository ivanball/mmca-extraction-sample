using Microsoft.Extensions.DependencyInjection;
using Contoso.Support.Orders.Application;
using Contoso.Support.Orders.Infrastructure;

namespace Contoso.Support.Orders.API;

/// <summary>
/// Composes the Orders module across its Application and Infrastructure layers. The API layer itself
/// registers nothing: its controllers are discovered by MVC.
/// </summary>
public static class DependencyInjection
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddOrdersModule()
        {
            services.AddModuleOrdersApplication();
            services.AddModuleOrdersInfrastructure();

            return services;
        }
    }
}
