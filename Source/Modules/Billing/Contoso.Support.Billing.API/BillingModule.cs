using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MMCA.Common.Application.Modules;
using MMCA.Common.Application.Settings;

namespace Contoso.Support.Billing.API;

/// <summary>
/// Billing module entry point discovered and registered by the framework's <c>ModuleLoader</c>.
/// A leaf module: no dependencies, so it relies on the default <c>Dependencies</c> and
/// <c>RequiresDependencies</c> from <see cref="IModule"/>.
/// </summary>
public sealed class BillingModule : IModule
{
    public string Name => "Billing";

    public void Register(IServiceCollection services, IConfigurationBuilder configuration, ApplicationSettings applicationSettings) =>
        services.AddBillingModule();
}
