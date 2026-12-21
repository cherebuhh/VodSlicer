using System.Text.Json;

namespace VodSlicer.Services;

/// <summary>Persisted user settings (%LOCALAPPDATA%\VodSlicer\settings.json).</summary>
public sealed class AppSettings
{
    /// <summary>Empty = follow the system UI language.</summary>
    public string Language { get; set; } = "";

    /// <summary>system | light | dark</summary>
    public string Theme { get; set; } = "system";

    /// <summary>Empty = Videos\VodSlicer.</summary>
    public string Folder { get; set; } = "";

    public int Threads { get; set; } = 4;

    /// <summary>exact | safe</summary>
    public string TrimMode { get; set; } = "exact";

    /// <summary>Optional custom path to ffmpeg.exe.</summary>
    public string FfmpegPath { get; set; } = "";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VodSlicer");

    private static string FilePath => Path.Combine(DataDir, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions);
                if (loaded is not null)
                {
                    if (loaded.Threads is < 1 or > 16) loaded.Threads = 4;
                    return loaded;
                }
            }
        }
        catch
        {
            // Corrupt or unreadable settings — fall back to defaults.
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch
        {
            // Settings persistence is best-effort.
        }
    }

    public string ResolveFolder()
    {
        if (!string.IsNullOrWhiteSpace(Folder)) return Folder;
        var videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        if (string.IsNullOrEmpty(videos)) videos = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(videos, "VodSlicer");
    }

    public string ResolveLanguage()
    {
        if (!string.IsNullOrWhiteSpace(Language)) return Language;
        return System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru" ? "ru" : "en";
    }
}
