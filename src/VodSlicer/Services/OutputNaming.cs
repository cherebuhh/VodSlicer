using System.Text.RegularExpressions;
using TwitchDownloaderCore.Services;

namespace VodSlicer.Services;

/// <summary>
/// Builds output file names and implements the "Title_1.mp4, Title_2.mp4, …" auto-numbering.
/// </summary>
public static partial class OutputNaming
{
    public const int MaxBaseLength = 100;

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    public static string BaseName(string? title, long videoId)
    {
        var name = FilenameService.ReplaceInvalidFilenameChars(title ?? string.Empty);
        name = Whitespace().Replace(name, " ").Trim().TrimEnd('.', ' ');
        if (name.Length > MaxBaseLength) name = name[..MaxBaseLength].TrimEnd('.', ' ');
        return name.Length == 0 ? $"twitch_{videoId}" : name;
    }

    public static string ExtensionFor(QualityOption? quality) => quality?.IsAudioOnly == true ? ".m4a" : ".mp4";

    /// <summary>Numbers N ≥ 1 for which "{baseName}_{N}.mp4" or ".m4a" already exists in the folder.</summary>
    public static int[] OccupiedNumbers(string folder, string baseName)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return [];
            var prefix = baseName + "_";
            var found = new SortedSet<int>();
            foreach (var path in Directory.EnumerateFiles(folder))
            {
                var fileName = Path.GetFileName(path);
                if (!fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                var ext = Path.GetExtension(fileName);
                if (!ext.Equals(".mp4", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".m4a", StringComparison.OrdinalIgnoreCase)) continue;
                var numSpan = fileName.AsSpan(prefix.Length, fileName.Length - prefix.Length - ext.Length);
                if (int.TryParse(numSpan, out var n) && n > 0) found.Add(n);
            }
            return [.. found];
        }
        catch
        {
            return [];
        }
    }

    public static int NextIndex(int[] occupied) => occupied.Length == 0 ? 1 : occupied[^1] + 1;

    public static string BuildPath(string folder, string baseName, int index, string extension)
        => Path.Combine(folder, $"{baseName}_{index}{extension}");

    /// <summary>Picks the next free numbered path (used as the core's file collision callback).</summary>
    public static FileInfo ResolveCollision(string folder, string baseName, string extension)
    {
        var occupied = OccupiedNumbers(folder, baseName);
        var next = NextIndex(occupied);
        while (true)
        {
            var candidate = new FileInfo(BuildPath(folder, baseName, next, extension));
            if (!candidate.Exists) return candidate;
            next++;
        }
    }
}
