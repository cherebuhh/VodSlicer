using System.IO.Compression;

namespace VodSlicer.Services;

public enum FfmpegStage
{
    Downloading,
    Extracting,
}

public readonly record struct FfmpegProgress(FfmpegStage Stage, long Received, long? Total);

/// <summary>Locates ffmpeg.exe and can download a static build on demand.</summary>
public static class FfmpegManager
{
    /// <summary>Stable "latest release essentials" alias from gyan.dev (redirects to the current versioned zip).</summary>
    public const string DownloadUrl = "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip";

    public static string InstallDir => Path.Combine(AppSettings.DataDir, "ffmpeg");

    public static string InstalledPath => Path.Combine(InstallDir, "ffmpeg.exe");

    public static string? Find(string? customPath)
    {
        if (!string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath)) return customPath;

        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe"),
            Path.Combine(AppContext.BaseDirectory, "ffmpeg", "ffmpeg.exe"),
            InstalledPath,
        };
        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate)) return candidate;
        }

        var pathVar = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathVar.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim().Trim('"'), "ffmpeg.exe");
                if (File.Exists(candidate)) return candidate;
            }
            catch
            {
                // Malformed PATH entry — ignore.
            }
        }

        return null;
    }

    /// <summary>Downloads the archive, extracts ffmpeg.exe into the app data folder and returns its path.</summary>
    public static async Task<string> DownloadAsync(IProgress<FfmpegProgress>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(InstallDir);
        var zipPath = Path.Combine(InstallDir, "ffmpeg-download.zip");
        var tmpExe = InstalledPath + ".tmp";

        try
        {
            using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("VodSlicer/0.1");
            using var response = await http.GetAsync(DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            progress?.Report(new FfmpegProgress(FfmpegStage.Downloading, 0, total));

            await using (var file = File.Create(zipPath))
            await using (var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            {
                var buffer = new byte[81920];
                long received = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    received += read;
                    progress?.Report(new FfmpegProgress(FfmpegStage.Downloading, received, total));
                }
            }

            progress?.Report(new FfmpegProgress(FfmpegStage.Extracting, 0, null));

            await Task.Run(() =>
            {
                using var zip = ZipFile.OpenRead(zipPath);
                var entry = zip.Entries.FirstOrDefault(e => e.FullName.Replace('\\', '/').EndsWith("/bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                            ?? zip.Entries.FirstOrDefault(e => e.Name.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                            ?? throw new InvalidDataException("ffmpeg.exe was not found in the archive.");
                entry.ExtractToFile(tmpExe, overwrite: true);
            }, ct).ConfigureAwait(false);

            File.Move(tmpExe, InstalledPath, overwrite: true);
            return InstalledPath;
        }
        finally
        {
            try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { /* best-effort cleanup */ }
            try { if (File.Exists(tmpExe)) File.Delete(tmpExe); } catch { /* best-effort cleanup */ }
        }
    }
}
