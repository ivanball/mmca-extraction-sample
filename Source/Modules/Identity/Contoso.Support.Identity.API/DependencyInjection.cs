using Microsoft.Extensions.DependencyInjection;
using Contoso.Support.Identity.Application;
using Contoso.Support.Identity.Infrastructure;

namespace Contoso.Support.Identity.API;

/// <summary>
/// Composes the Identity module across its Application and Infrastructure layers. The API layer itself
/// registers nothing: its controller is discovered by MVC, and its module seeder by the ModuleLoader.
/// </summary>
public static class DependencyInjection
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddIdentityModule()
        {
            services.AddModuleIdentityApplication();
            services.AddModuleIdentityInfrastructure();

            return services;
        }
    }
}
