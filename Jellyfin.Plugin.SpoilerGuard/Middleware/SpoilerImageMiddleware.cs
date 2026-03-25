using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Jellyfin.Plugin.SpoilerGuard.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using SixLabors.Fonts;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace Jellyfin.Plugin.SpoilerGuard.Middleware;

/// <summary>
/// Intercepts Jellyfin image requests and replaces thumbnails for unwatched episodes
/// (in protected series) with a spoiler-safe placeholder image.
/// </summary>
public partial class SpoilerImageMiddleware
{
    // Matches /Items/{guid}/Images/Primary or /Items/{guid}/Images/Thumb etc.
    // Handles base URLs by removing the strict start anchor ^
    [GeneratedRegex(@"/Items/(?<itemId>[0-9a-fA-F\-]+)/Images/(?<imageType>Primary|Thumb|Screenshot|Backdrop)",
        RegexOptions.IgnoreCase)]
    private static partial Regex ImagePathRegex();

    private readonly RequestDelegate _next;
    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly IUserDataManager _userDataManager;
    private readonly IAuthorizationContext _authContext;
    private readonly ILogger<SpoilerImageMiddleware> _logger;

    public SpoilerImageMiddleware(
        RequestDelegate next,
        ILibraryManager libraryManager,
        IUserManager userManager,
        IUserDataManager userDataManager,
        IAuthorizationContext authContext,
        ILogger<SpoilerImageMiddleware> logger)
    {
        _next = next;
        _libraryManager = libraryManager;
        _userManager = userManager;
        _userDataManager = userDataManager;
        _authContext = authContext;
        _logger = logger;
    }

    /// <summary>Main middleware invoke — called for every HTTP request.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        var config = Plugin.Instance?.Configuration;

        // Fast-path: nothing protected at all, skip entirely
        if (config is null || !config.HasAnyProtection())
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        var path = context.Request.Path.Value ?? string.Empty;
        var match = ImagePathRegex().Match(path);
        if (!match.Success)
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        var itemIdStr = match.Groups["itemId"].Value;
        if (!Guid.TryParse(itemIdStr, out var itemId))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        // Only care about episodes
        BaseItem? item;
        try
        {
            item = _libraryManager.GetItemById(itemId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[SPOILERGUARD] GetItemById failed for {ItemId}", itemIdStr);
            await _next(context).ConfigureAwait(false);
            return;
        }

        if (item is null)
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        if (item is not Episode episode)
        {
            // If it's a Season or Series, we don't hide it (yet), unless user wants to
            await _next(context).ConfigureAwait(false);
            return;
        }

        // Check if this episode's series is protected
        var seriesId = episode.SeriesId.ToString();

        // Log at Information level so it's visible with default Jellyfin logging
        _logger.LogInformation("[SPOILERGUARD] Request for {Episode} (series {SeriesId})", episode.Name, seriesId);

        if (!config.IsSeriesProtected(seriesId))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        // Try to get the authenticated user and check watch status
        bool hasUser = false;
        try
        {
            var auth = await _authContext.GetAuthorizationInfo(context.Request).ConfigureAwait(false);
            var user = auth?.User;
            if (user is not null)
            {
                hasUser = true;
                var userData = _userDataManager.GetUserData(user, episode);
                if (userData.Played)
                {
                    _logger.LogInformation("[SPOILERGUARD] {Episode} already watched by user {UserId}, showing real thumbnail", episode.Name, user.Id);
                    await _next(context).ConfigureAwait(false);
                    return;
                }
            }
            else
            {
                _logger.LogDebug("[SPOILERGUARD] No user found in request for {Episode}", episode.Name);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[SPOILERGUARD] Auth check failed for {Episode}", episode.Name);
        }

        if (!hasUser && !config.ProtectUnauthenticatedRequests)
        {
            // By default, if we can't identify the user, we pass through to avoid blocking images for guests
            // unless the user has explicitly enabled "Protect Unauthenticated Requests".
            _logger.LogDebug("[SPOILERGUARD] Passing through unauthenticated request for {Episode}", episode.Name);
            await _next(context).ConfigureAwait(false);
            return;
        }

        // Episode is unwatched (or anon) in a protected series — serve placeholder
        _logger.LogWarning("[SPOILERGUARD] BLOCKING thumbnail for unwatched episode {Episode} (series {SeriesId})", episode.Name, seriesId);

        await ServePlaceholderImageAsync(context).ConfigureAwait(false);
    }

    /// <summary>Generates and streams a spoiler-safe placeholder image.</summary>
    private static async Task ServePlaceholderImageAsync(HttpContext context)
    {
        const int width = 500;
        const int height = 281; // 16:9

        using var image = new Image<Rgba32>(width, height);

        image.Mutate(ctx =>
        {
            // Dark navy background
            ctx.Fill(Color.ParseHex("#0d1117"));

            // Red banner across the middle
            ctx.Fill(Color.ParseHex("#c0392b"), new RectangleF(0, height / 2f - 45, width, 90));
        });

        // Try to draw "SPOILER" text using any available system font
        try
        {
            FontFamily fontFamily;
            bool found = SystemFonts.TryGet("DejaVu Sans", out fontFamily)
                      || SystemFonts.TryGet("Liberation Sans", out fontFamily)
                      || SystemFonts.TryGet("FreeSans", out fontFamily)
                      || SystemFonts.TryGet("Arial", out fontFamily)
                      || SystemFonts.TryGet("Helvetica", out fontFamily);

            if (found)
            {
                var font = fontFamily.CreateFont(52, FontStyle.Bold);
                var opts = new RichTextOptions(font)
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Origin = new PointF(width / 2f, height / 2f)
                };
                image.Mutate(ctx => ctx.DrawText(opts, "SPOILER", Color.White));

                // Smaller label at bottom
                var smallFont = fontFamily.CreateFont(18, FontStyle.Regular);
                var smallOpts = new RichTextOptions(smallFont)
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Origin = new PointF(width / 2f, height - 30)
                };
                image.Mutate(ctx => ctx.DrawText(smallOpts, "Watch this episode to reveal thumbnail", Color.ParseHex("#8b949e")));
            }
        }
        catch
        {
            // Font rendering failed — red banner is still clearly visible
        }

        var ms = new MemoryStream();
        await image.SaveAsJpegAsync(ms).ConfigureAwait(false);
        ms.Position = 0;

        context.Response.StatusCode = 200;
        context.Response.ContentType = "image/jpeg";
        context.Response.Headers["Cache-Control"] = "no-store";
        context.Response.ContentLength = ms.Length;

        await ms.CopyToAsync(context.Response.Body).ConfigureAwait(false);
    }
}
