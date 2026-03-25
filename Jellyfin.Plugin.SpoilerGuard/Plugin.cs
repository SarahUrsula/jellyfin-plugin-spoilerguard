using System;
using System.Collections.Generic;
using Jellyfin.Plugin.SpoilerGuard.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.SpoilerGuard;

/// <summary>
/// SpoilerGuard plugin — blurs or hides episode thumbnails for unwatched episodes
/// on a per-series basis to prevent spoilers.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <inheritdoc />
    public override string Name => "SpoilerGuard";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("3f8e2a1b-4c5d-4e6f-87a9-1b2c3d4e5f60");

    /// <inheritdoc />
    public override string Description => "Hides or blurs episode thumbnails for unwatched episodes to prevent spoilers. Configure per series.";

    /// <summary>Gets the singleton instance of the plugin.</summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        return new[]
        {
            new PluginPageInfo
            {
                Name = this.Name,
                EmbeddedResourcePath = $"{GetType().Namespace}.Configuration.configPage.html"
            }
        };
    }
}
