using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MMCA.Common.Application.Modules;
using MMCA.Common.Application.Settings;

namespace Contoso.Support.Orders.API;

/// <summary>
/// Orders module entry point discovered and registered by the framework's <c>ModuleLoader</c>.
/// A leaf module: no dependencies, so it relies on the default <c>Dependencies</c> and
/// <c>RequiresDependencies</c> from <see cref="IModule"/>.
/// </summary>
public sealed class OrdersModule : IModule
{
    public string Name => "Orders";

    public void Register(IServiceCollection services, IConfigurationBuilder configuration, ApplicationSettings applicationSettings) =>
        services.AddOrdersModule();
}
