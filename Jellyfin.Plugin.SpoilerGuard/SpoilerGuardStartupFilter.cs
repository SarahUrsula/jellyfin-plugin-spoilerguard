using System;
using Jellyfin.Plugin.SpoilerGuard.Middleware;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SpoilerGuard;

/// <summary>
/// Startup filter that injects <see cref="SpoilerImageMiddleware"/> into the
/// ASP.NET Core pipeline early enough to intercept all image requests.
/// This is the correct way to add middleware from a Jellyfin plugin, since
/// plugins cannot call app.UseMiddleware() directly — but IStartupFilter
/// implementations registered in ConfigureServices ARE picked up when the
/// middleware pipeline is built.
/// </summary>
public class SpoilerGuardStartupFilter : IStartupFilter
{
    private readonly ILogger<SpoilerGuardStartupFilter> _logger;

    /// <summary>Initializes a new instance of the <see cref="SpoilerGuardStartupFilter"/> class.</summary>
    public SpoilerGuardStartupFilter(ILogger<SpoilerGuardStartupFilter> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        return builder =>
        {
            _logger.LogWarning("[SPOILERGUARD] IStartupFilter.Configure called — registering SpoilerImageMiddleware");
            Console.Error.WriteLine("[SPOILERGUARD] IStartupFilter.Configure called — registering SpoilerImageMiddleware");

            // Add our middleware FIRST so it runs before routing/caching
            builder.UseMiddleware<SpoilerImageMiddleware>();
            next(builder);
        };
    }
}
