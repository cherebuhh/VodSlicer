using TwitchDownloaderCore;
using TwitchDownloaderCore.Models;
using TwitchDownloaderCore.TwitchObjects.Gql;
using TwitchDownloaderCore.Tools;

namespace VodSlicer.Services;

public sealed record QualityOption(string Name, string DisplayName, int BitRate, bool IsAudioOnly);

public sealed class VodInfo
{
    public long Id { get; init; }
    public string Title { get; init; } = "";
    public string StreamerName { get; init; } = "";
    public string Game { get; init; } = "";
    public DateTimeOffset CreatedAt { get; init; }
    public int LengthSeconds { get; init; }
    public int ViewCount { get; init; }
    public string? ThumbnailUrl { get; init; }
    public IReadOnlyList<QualityOption> Qualities { get; init; } = [];
}

public enum VodErrorKind
{
    NotFound,
    Restricted,
    Network,
    Unknown,
}

public sealed class VodException : Exception
{
    public VodErrorKind Kind { get; }

    public VodException(VodErrorKind kind, string message, Exception? inner = null) : base(message, inner)
    {
        Kind = kind;
    }
}

/// <summary>Fetches VOD metadata and the list of available qualities from Twitch.</summary>
public static class VodService
{
    public static long ParseVideoId(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return -1;
        var text = input.Trim();
        if (long.TryParse(text, out var raw) && raw > 0) return raw;
        var match = IdParse.MatchVideoId(text);
        return match is { Success: true } && long.TryParse(match.ValueSpan, out var id) && id > 0 ? id : -1;
    }

    /// <summary>If the URL carries "?t=1h2m3s", returns that offset in seconds.</summary>
    public static int? TryGetUrlStartSeconds(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var match = TwitchRegex.UrlTimeCode.Match(input);
        if (!match.Success) return null;
        var span = UrlTimeCode.Parse(match.ValueSpan);
        return span > TimeSpan.Zero ? (int)span.TotalSeconds : null;
    }

    public static async Task<VodInfo> FetchAsync(long id, CancellationToken ct = default)
    {
        GqlVideoResponse infoResponse;
        GqlVideoTokenResponse tokenResponse;
        try
        {
            var infoTask = TwitchHelper.GetVideoInfo(id);
            var tokenTask = TwitchHelper.GetVideoToken(id, "");
            await Task.WhenAll(infoTask, tokenTask).WaitAsync(ct);
            infoResponse = infoTask.Result;
            tokenResponse = tokenTask.Result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new VodException(VodErrorKind.Network, ex.Message, ex);
        }

        var video = infoResponse?.data?.video;
        var token = tokenResponse?.data?.videoPlaybackAccessToken;
        if (video is null || token is null || string.IsNullOrEmpty(token.value))
        {
            throw new VodException(VodErrorKind.NotFound, "VOD not found");
        }

        string playlist;
        try
        {
            playlist = await TwitchHelper.GetVideoPlaylist(id, token.value, token.signature).WaitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new VodException(VodErrorKind.Network, ex.Message, ex);
        }

        if (playlist.Contains("vod_manifest_restricted", StringComparison.Ordinal) || playlist.Contains("unauthorized_entitlements", StringComparison.Ordinal))
        {
            throw new VodException(VodErrorKind.Restricted, "Restricted VOD");
        }

        var m3u8 = M3U8.Parse(playlist);

        // Twitch puts geo-blocked / login-only renditions into the master playlist's
        // "com.amazon.ivs.unavailable-media" session data, and VideoQualities.FromM3U8 merges them
        // into the quality list. Such renditions are not downloadable (their playlist URLs return 403),
        // so keep only streams that are actually listed in the playlist.
        var availablePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var stream in m3u8.Streams)
        {
            availablePaths.Add(stream.Path);
        }

        var qualities = VideoQualities.FromM3U8(m3u8)
            .Where(q => availablePaths.Contains(q.Item.Path))
            .ToList();

        // Some VODs expose vertical renditions ("1080p60-Portrait") next to the regular ones. Hide a portrait
        // rendition when the same quality is available in normal landscape form, so the list stays short.
        const string portraitSuffix = "-Portrait";
        var landscapeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var quality in qualities)
        {
            var isAudio = quality.Name.Contains("audio", StringComparison.OrdinalIgnoreCase)
                          || quality.Path.Contains("/audio_only/", StringComparison.OrdinalIgnoreCase);
            if (!isAudio && !quality.Name.Contains("Portrait", StringComparison.OrdinalIgnoreCase))
            {
                landscapeNames.Add(quality.Name);
            }
        }

        var list = new List<QualityOption>();
        foreach (var quality in qualities)
        {
            var isAudio = quality.Name.Contains("audio", StringComparison.OrdinalIgnoreCase)
                          || quality.Path.Contains("/audio_only/", StringComparison.OrdinalIgnoreCase);
            if (!isAudio
                && quality.Name.EndsWith(portraitSuffix, StringComparison.OrdinalIgnoreCase)
                && landscapeNames.Contains(quality.Name[..^portraitSuffix.Length]))
            {
                continue;
            }

            var display = isAudio ? Loc.T("q.audio") : quality.Name;
            list.Add(new QualityOption(quality.Name, display, quality.BitRate, isAudio));
        }

        if (list.Count == 0)
        {
            throw new VodException(VodErrorKind.NotFound, "No playable qualities");
        }

        return new VodInfo
        {
            Id = id,
            Title = video.title ?? "",
            StreamerName = string.IsNullOrWhiteSpace(video.owner?.displayName) ? (video.owner?.login ?? "") : video.owner.displayName,
            Game = video.game?.displayName ?? "",
            CreatedAt = video.createdAt,
            LengthSeconds = Math.Max(0, video.lengthSeconds),
            ViewCount = video.viewCount,
            ThumbnailUrl = video.thumbnailURLs?.FirstOrDefault(u => !string.IsNullOrWhiteSpace(u)),
            Qualities = list,
        };
    }
}
