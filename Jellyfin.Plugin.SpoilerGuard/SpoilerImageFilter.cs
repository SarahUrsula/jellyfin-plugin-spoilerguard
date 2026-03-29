using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using MediaBrowser.Controller.Session;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;
using SixLabors.Fonts;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace Jellyfin.Plugin.SpoilerGuard;

/// <summary>
/// Global MVC action filter that intercepts Jellyfin image requests and serves
/// a spoiler placeholder for unwatched episodes in protected series.
/// Registered via MvcOptions in RegisterServices so it is wired up before the app builds.
/// </summary>
public class SpoilerImageFilter : IAsyncActionFilter
{
    private readonly ILibraryManager _libraryManager;
    private readonly IUserDataManager _userDataManager;
    private readonly IUserManager _userManager;
    private readonly IAuthorizationContext _authContext;
    private readonly ISessionManager _sessionManager;
    private readonly ILogger<SpoilerImageFilter> _logger;

    public SpoilerImageFilter(
        ILibraryManager libraryManager,
        IUserDataManager userDataManager,
        IUserManager userManager,
        IAuthorizationContext authContext,
        ISessionManager sessionManager,
        ILogger<SpoilerImageFilter> logger)
    {
        _libraryManager = libraryManager;
        _userDataManager = userDataManager;
        _userManager = userManager;
        _authContext = authContext;
        _sessionManager = sessionManager;
        _logger = logger;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var config = Plugin.Instance?.Configuration;

        if (config is null || !config.HasAnyProtection())
        {
            await next().ConfigureAwait(false);
            return;
        }

        var routeValues = context.RouteData.Values;
        if (!routeValues.TryGetValue("itemId", out var itemIdObj) ||
            !routeValues.TryGetValue("imageType", out _))
        {
            await next().ConfigureAwait(false);
            return;
        }

        var itemIdStr = itemIdObj?.ToString() ?? string.Empty;
        if (!Guid.TryParse(itemIdStr, out var itemId))
        {
            await next().ConfigureAwait(false);
            return;
        }

        MediaBrowser.Controller.Entities.BaseItem? item;
        try { item = _libraryManager.GetItemById(itemId); }
        catch { await next().ConfigureAwait(false); return; }

        if (item is null || item is not Episode episode)
        {
            await next().ConfigureAwait(false);
            return;
        }

        var seriesId = episode.SeriesId.ToString();
        _logger.LogInformation("[SPOILERGUARD] Filter: checking episode {Episode} (series {SeriesId})", episode.Name, seriesId);

        if (!config.IsSeriesProtected(seriesId))
        {
            await next().ConfigureAwait(false);
            return;
        }

        bool hasUser = false;
        try
        {
            // Primary auth: token from Authorization header or ?ApiKey query param
            var auth = await _authContext.GetAuthorizationInfo(context.HttpContext.Request).ConfigureAwait(false);
            var user = auth?.User;

            // Fallback: match request IP against active Jellyfin sessions.
            // Image requests carry no auth token (browser <img> tags), so we identify
            // the viewer by finding the session with a matching remote IP.
            // Works reliably on a home server where one person uses one IP at a time.
            if (user is null)
            {
                var remoteIp = context.HttpContext.Connection.RemoteIpAddress;
                if (remoteIp is not null)
                {
                    // Normalise IPv4-mapped IPv6 (::ffff:x.x.x.x) to plain IPv4
                    if (remoteIp.IsIPv4MappedToIPv6)
                    {
                        remoteIp = remoteIp.MapToIPv4();
                    }

                    var remoteIpStr = remoteIp.ToString();
                    var matchingSessions = _sessionManager.Sessions
                        .Where(s => s.UserId != Guid.Empty && MatchesIp(s.RemoteEndPoint, remoteIpStr))
                        .DistinctBy(s => s.UserId)
                        .ToList();

                    if (matchingSessions.Count == 1)
                    {
                        user = _userManager.GetUserById(matchingSessions[0].UserId);
                        _logger.LogDebug("[SPOILERGUARD] Identified user {UserId} via session IP {IP}", matchingSessions[0].UserId, remoteIpStr);
                    }
                    else if (matchingSessions.Count > 1)
                    {
                        _logger.LogDebug("[SPOILERGUARD] Multiple sessions from {IP}, cannot identify user", remoteIpStr);
                    }
                }
            }

            if (user is not null)
            {
                hasUser = true;
                var userData = _userDataManager.GetUserData(user, episode);
                if (userData.Played)
                {
                    _logger.LogInformation("[SPOILERGUARD] {Episode} already watched by {UserId}, showing real thumbnail", episode.Name, user.Id);
                    await next().ConfigureAwait(false);
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[SPOILERGUARD] Filter: auth/session check failed");
        }

        if (!hasUser && !config.ProtectUnauthenticatedRequests)
        {
            await next().ConfigureAwait(false);
            return;
        }

        _logger.LogWarning("[SPOILERGUARD] Filter: BLOCKING thumbnail for {Episode}", episode.Name);

        // Serve the spoiler placeholder instead of the real image
        var imageBytes = await GenerateSpoilerImageAsync().ConfigureAwait(false);
        context.Result = new FileContentResult(imageBytes, "image/jpeg")
        {
            EnableRangeProcessing = false
        };
        context.HttpContext.Response.Headers["Cache-Control"] = "no-store";
    }

    /// <summary>
    /// Returns true if a session's RemoteEndPoint matches the given IP string.
    /// RemoteEndPoint may be "ip" or "ip:port".
    /// </summary>
    private static bool MatchesIp(string? remoteEndPoint, string ip)
    {
        if (string.IsNullOrEmpty(remoteEndPoint))
        {
            return false;
        }

        // Strip port if present
        var endpointIp = remoteEndPoint.Contains(":", StringComparison.Ordinal) && !remoteEndPoint.StartsWith("[", StringComparison.Ordinal)
            ? remoteEndPoint.Split(':')[0]
            : remoteEndPoint;

        return string.Equals(endpointIp, ip, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<byte[]> GenerateSpoilerImageAsync()
    {
        const int width = 500;
        const int height = 281;

        using var image = new Image<Rgba32>(width, height);

        image.Mutate(ctx =>
        {
            ctx.Fill(Color.ParseHex("#0d1117"));
            ctx.Fill(Color.ParseHex("#c0392b"), new RectangleF(0, height / 2f - 45, width, 90));
        });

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
        catch { /* font rendering failed — red banner is still visible */ }

        using var ms = new MemoryStream();
        await image.SaveAsJpegAsync(ms).ConfigureAwait(false);
        return ms.ToArray();
    }
}
