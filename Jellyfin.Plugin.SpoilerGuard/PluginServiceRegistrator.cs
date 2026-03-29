using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.SpoilerGuard;

/// <summary>
/// Registers SpoilerGuard services.
/// <see cref="SpoilerImageFilter"/> is registered as a global MVC action filter,
/// which is the correct way for a Jellyfin plugin to intercept image controller
/// actions — Jellyfin does not support IStartupFilter from plugins.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddScoped<SpoilerImageFilter>();
        serviceCollection.Configure<MvcOptions>(options =>
        {
            options.Filters.AddService<SpoilerImageFilter>();
        });
    }
}
