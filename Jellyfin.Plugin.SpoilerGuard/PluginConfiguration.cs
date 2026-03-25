using System.Collections.Generic;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.SpoilerGuard.Configuration;

/// <summary>
/// Plugin configuration model.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// When true, any series not explicitly excluded is treated as protected.
    /// This means new series added to the library are automatically protected.
    /// When false (default), only series in ProtectedSeriesIds are protected.
    /// </summary>
    public bool AutoProtectNewSeries { get; set; } = false;

    /// <summary>
    /// Series explicitly turned ON (used when AutoProtectNewSeries is false).
    /// </summary>
    public List<string> ProtectedSeriesIds { get; set; } = new();

    /// <summary>
    /// Series explicitly turned OFF (used when AutoProtectNewSeries is true).
    /// </summary>
    public List<string> UnprotectedSeriesIds { get; set; } = new();

    /// <summary>
    /// Show a blurred thumbnail instead of a solid placeholder.
    /// </summary>
    public bool BlurInsteadOfHide { get; set; } = false;

    /// <summary>
    /// Also protect image requests that have no authenticated user.
    /// </summary>
    public bool ProtectUnauthenticatedRequests { get; set; } = false;

    /// <summary>Returns whether a given series ID is currently protected.</summary>
    public bool IsSeriesProtected(string seriesId)
    {
        if (AutoProtectNewSeries)
            return !UnprotectedSeriesIds.Contains(seriesId, System.StringComparer.OrdinalIgnoreCase);
        else
            return ProtectedSeriesIds.Contains(seriesId, System.StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Returns true if any protection is active (used for middleware fast-path).</summary>
    public bool HasAnyProtection()
    {
        return AutoProtectNewSeries || ProtectedSeriesIds.Count > 0;
    }

    /// <summary>Sets protection for a series, updating the correct list.</summary>
    public void SetSeriesProtection(string seriesId, bool protect)
    {
        if (AutoProtectNewSeries)
        {
            if (protect)
                RemoveSeriesFromList(UnprotectedSeriesIds, seriesId);
            else if (!UnprotectedSeriesIds.Contains(seriesId, System.StringComparer.OrdinalIgnoreCase))
                UnprotectedSeriesIds.Add(seriesId);
        }
        else
        {
            if (protect && !ProtectedSeriesIds.Contains(seriesId, System.StringComparer.OrdinalIgnoreCase))
                ProtectedSeriesIds.Add(seriesId);
            else if (!protect)
                RemoveSeriesFromList(ProtectedSeriesIds, seriesId);
        }
    }

    private static void RemoveSeriesFromList(System.Collections.Generic.List<string> list, string seriesId)
    {
        list.RemoveAll(id => id.Equals(seriesId, System.StringComparison.OrdinalIgnoreCase));
    }
}
