using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.SpoilerGuard;

/// <summary>
/// Registers SpoilerGuard services.
/// The middleware is injected via <see cref="SpoilerGuardStartupFilter"/> which
/// implements <see cref="IStartupFilter"/>.
/// We also register <see cref="SpoilerImageFilter"/> as a global MVC filter for
/// extra reliability in case the middleware pipeline is bypassed.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        // Register middleware via StartupFilter
        serviceCollection.AddSingleton<IStartupFilter, SpoilerGuardStartupFilter>();

        // Register the Action Filter
        serviceCollection.AddScoped<SpoilerImageFilter>();
        serviceCollection.Configure<MvcOptions>(options =>
        {
            options.Filters.AddService<SpoilerImageFilter>();
        });
    }
}
