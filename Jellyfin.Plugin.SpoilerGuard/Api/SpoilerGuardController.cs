using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text.Json.Serialization;
using Jellyfin.Plugin.SpoilerGuard.Configuration;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Entities.TV;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Jellyfin.Plugin.SpoilerGuard.Api;

/// <summary>Response model for a series with its protection status.</summary>
public class SeriesProtectionStatus
{
    [JsonPropertyName("seriesId")]
    public string SeriesId { get; set; } = string.Empty;
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
    [JsonPropertyName("isProtected")]
    public bool IsProtected { get; set; }
}

/// <summary>Request body for updating series protection.</summary>
public class SetProtectionRequest
{
    [Required]
    public bool Protect { get; set; }
}

/// <summary>
/// REST API controller for SpoilerGuard.
/// </summary>
[ApiController]
[Route("SpoilerGuard")]
public class SpoilerGuardController : ControllerBase
{
    private readonly ILibraryManager _libraryManager;

    public SpoilerGuardController(ILibraryManager libraryManager)
    {
        _libraryManager = libraryManager;
    }

    private static PluginConfiguration Config =>
        Plugin.Instance?.Configuration ?? new PluginConfiguration();

    private static void SaveConfig(PluginConfiguration config) =>
        Plugin.Instance?.SaveConfiguration(config);

    /// <summary>
    /// GET /SpoilerGuard/FilterStatus
    /// Returns whether our MVC filter is registered in MvcOptions.
    /// </summary>
    [HttpGet("FilterStatus")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult GetFilterStatus()
    {
        var mvcOpts = HttpContext.RequestServices
            .GetService(typeof(Microsoft.Extensions.Options.IOptions<MvcOptions>))
            as Microsoft.Extensions.Options.IOptions<MvcOptions>;

        if (mvcOpts == null)
            return Ok(new { Error = "IOptions<MvcOptions> not resolvable from DI" });

        var filters = mvcOpts.Value.Filters
            .Select(f => f is ServiceFilterAttribute sf
                ? $"ServiceFilter({sf.ServiceType.Name})"
                : f.GetType().Name)
            .ToList();

        return Ok(new { RegisteredFilters = filters, Count = filters.Count });
    }

    /// <summary>
    /// GET /SpoilerGuard/Debug
    /// Returns diagnostic info — total items and a breakdown by type.
    /// </summary>
    [HttpGet("Debug")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult GetDebug()
    {
        try
        {
            var seriesDirect = _libraryManager.GetItemList(new MediaBrowser.Controller.Entities.InternalItemsQuery
            {
                IncludeItemTypes = new[] { Jellyfin.Data.Enums.BaseItemKind.Series },
                Recursive = true
            });

            return Ok(new
            {
                SeriesCount = seriesDirect.Count,
                SeriesSample = seriesDirect.Take(10).Select(s => new { s.Name, Type = s.GetType().Name })
            });
        }
        catch (Exception ex)
        {
            return Ok(new { Error = ex.Message, StackTrace = ex.StackTrace });
        }
    }

    /// <summary>
    /// GET /SpoilerGuard/Series
    /// Returns all TV series in the library with their current protection status.
    /// </summary>
    [HttpGet("Series")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<IEnumerable<SeriesProtectionStatus>> GetAllSeries()
    {
        var config = Config;

        var allSeries = _libraryManager.GetItemList(new MediaBrowser.Controller.Entities.InternalItemsQuery
        {
            IncludeItemTypes = new[] { Jellyfin.Data.Enums.BaseItemKind.Series },
            Recursive = true
        });

        var result = allSeries
            .OfType<Series>()
            .OrderBy(s => s.SortName)
            .Select(s => new SeriesProtectionStatus
            {
                SeriesId = s.Id.ToString(),
                Name = s.Name,
                IsProtected = config.IsSeriesProtected(s.Id.ToString())
            });

        return Ok(result);
    }

    /// <summary>
    /// GET /SpoilerGuard/Series/{seriesId}
    /// Returns the protection status for a specific series.
    /// </summary>
    [HttpGet("Series/{seriesId}")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<SeriesProtectionStatus> GetSeries([FromRoute] string seriesId)
    {
        if (!Guid.TryParse(seriesId, out var guid))
            return BadRequest("Invalid series ID format.");

        var item = _libraryManager.GetItemById(guid);
        if (item is not Series series)
            return NotFound();

        return Ok(new SeriesProtectionStatus
        {
            SeriesId = seriesId,
            Name = series.Name,
            IsProtected = Config.ProtectedSeriesIds.Contains(seriesId)
        });
    }

    /// <summary>
    /// POST /SpoilerGuard/Series/{seriesId}
    /// Enable or disable spoiler protection for a series.
    /// Body: { "protect": true/false }
    /// </summary>
    [HttpPost("Series/{seriesId}")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<SeriesProtectionStatus> SetSeriesProtection(
        [FromRoute] string seriesId,
        [FromBody] SetProtectionRequest request)
    {
        if (!Guid.TryParse(seriesId, out var guid))
            return BadRequest("Invalid series ID format.");

        var item = _libraryManager.GetItemById(guid);
        if (item is not Series series)
            return NotFound();

        var config = Config;
        config.SetSeriesProtection(seriesId, request.Protect);
        SaveConfig(config);

        return Ok(new SeriesProtectionStatus
        {
            SeriesId = seriesId,
            Name = series.Name,
            IsProtected = request.Protect
        });
    }

    /// <summary>
    /// GET /SpoilerGuard/Config
    /// Returns current plugin configuration.
    /// </summary>
    [HttpGet("Config")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<PluginConfiguration> GetConfig() => Ok(Config);

    /// <summary>
    /// POST /SpoilerGuard/Config
    /// Updates global plugin settings (blur vs hide, unauthenticated protection).
    /// </summary>
    [HttpPost("Config")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public ActionResult UpdateConfig([FromBody] PluginConfiguration newConfig)
    {
        var config = Config;
        config.BlurInsteadOfHide = newConfig.BlurInsteadOfHide;
        config.ProtectUnauthenticatedRequests = newConfig.ProtectUnauthenticatedRequests;
        config.AutoProtectNewSeries = newConfig.AutoProtectNewSeries;
        SaveConfig(config);
        return NoContent();
    }
}
