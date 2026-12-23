using System.Globalization;

namespace VodSlicer.Services;

/// <summary>Lightweight RU/EN localization for the single-window UI.</summary>
public static class Loc
{
    // Declared before Strings: the set.about entry reads it while the dictionary is being initialised.
    public static string AppVersion { get; } = GetAppVersion();

    private static string GetAppVersion()
    {
        var v = typeof(Loc).Assembly.GetName().Version;
        return v is null ? "0.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
    }

    private static readonly Dictionary<string, (string Ru, string En)> Strings = new()
    {
        // title bar / common
        ["tb.settings"] = ("Настройки", "Settings"),
        ["a11y.start"] = ("Начало отрезка", "Segment start"),
        ["a11y.end"] = ("Конец отрезка", "Segment end"),
        ["common.cancel"] = ("Отмена", "Cancel"),
        ["common.close"] = ("Закрыть", "Close"),

        // page
        ["page.title"] = ("Нарезка записи", "Trim a recording"),
        ["page.sub"] = ("Вставьте ссылку на запись Twitch — скачаем только нужный отрезок", "Paste a Twitch VOD link — we'll download only the segment you need"),
        ["url.ph"] = ("Вставьте ссылку на запись Twitch — например, twitch.tv/videos/2456789012", "Paste a Twitch VOD link — e.g. twitch.tv/videos/2456789012"),
        ["url.get"] = ("Получить", "Fetch"),
        ["url.loading"] = ("Загружаю…", "Fetching…"),

        // errors
        ["error.fetch.title"] = ("Не удалось получить запись", "Couldn't fetch the recording"),
        ["error.invalidUrl"] = ("Проверьте ссылку — она должна вести на запись вида twitch.tv/videos/1234567890", "Check the link — it should point to a VOD like twitch.tv/videos/1234567890"),
        ["error.notFound"] = ("Запись не найдена или уже удалена", "The VOD wasn't found or has been deleted"),
        ["error.restricted"] = ("У записи ограниченный доступ — для её загрузки нужен OAuth", "This VOD is restricted — OAuth is required to download it"),
        ["error.network"] = ("Ошибка сети: {0}", "Network error: {0}"),
        ["error.unknown"] = ("Не удалось загрузить запись: {0}", "Failed to fetch the VOD: {0}"),

        // video card
        ["video.badge"] = ("ЗАПИСЬ", "VOD"),
        ["video.empty"] = ("Сведения о записи появятся здесь", "VOD details will appear here"),
        ["prop.game"] = ("Категория", "Category"),
        ["prop.views"] = ("Просмотры", "Views"),
        ["prop.len"] = ("Длительность", "Duration"),
        ["game.none"] = ("Без категории", "No category"),

        // form
        ["sec.quality"] = ("Качество", "Quality"),
        ["quality.desc"] = ("Оценка размера: ≈ {0}", "Estimated size: ≈ {0}"),
        ["sec.trim"] = ("Отрезок", "Segment"),
        ["trim.desc"] = ("{0} из {1}", "{0} of {1}"),
        ["sec.folder"] = ("Папка", "Folder"),
        ["folder.change"] = ("Изменить", "Change"),
        ["save.auto"] = ("Автонумерация", "Auto-numbering"),
        ["save.free"] = ("Имя свободно — файл станет {0}", "Name is free — the file will be {0}"),
        ["save.taken"] = ("Уже занято: {0} — новый файл станет {1}", "Already taken: {0} — the new file will be {1}"),
        ["save.and"] = (" и ", " and "),
        ["dl.button"] = ("Скачать отрезок", "Download segment"),
        ["dl.buttonSize"] = ("Скачать отрезок · ≈ {0}", "Download segment · ≈ {0}"),
        ["q.audio"] = ("Только звук", "Audio only"),

        // empty right panel
        ["empty.title"] = ("Вставьте ссылку и нажмите «Получить»", "Paste a link and click “Fetch”"),
        ["empty.sub"] = ("Например: https://www.twitch.tv/videos/2456789012", "For example: https://www.twitch.tv/videos/2456789012"),

        // progress
        ["pg.title"] = ("Скачиваем отрезок", "Downloading segment"),
        ["pg.phase.preparing"] = ("Получаем сведения о записи…", "Fetching VOD info…"),
        ["pg.phase.downloading"] = ("Скачиваем фрагменты…", "Downloading fragments…"),
        ["pg.phase.verifying"] = ("Проверяем фрагменты…", "Verifying fragments…"),
        ["pg.phase.redownloading"] = ("Докачиваем недостающие фрагменты…", "Redownloading missing fragments…"),
        ["pg.phase.finalizing"] = ("Собираем видео (FFmpeg)…", "Finalizing video (FFmpeg)…"),
        ["pg.speed"] = ("Скорость", "Speed"),
        ["pg.left"] = ("Осталось", "Time left"),
        ["pg.done"] = ("Скачано", "Downloaded"),
        ["pg.cancel"] = ("Отменить", "Cancel"),
        ["pg.cancelling"] = ("Отменяю…", "Cancelling…"),
        ["pg.of"] = ("{0} из {1}", "{0} of {1}"),

        // done
        ["done.title"] = ("Отрезок сохранён", "Segment saved"),
        ["done.open"] = ("Открыть файл", "Open file"),
        ["done.folder"] = ("Показать в папке", "Show in folder"),
        ["done.more"] = ("Нарезать ещё отрезок", "Cut another segment"),
        ["done.next"] = ("Следующий отрезок сохранится как {0}", "The next segment will be saved as {0}"),

        // download errors
        ["dl.error.title"] = ("Не удалось скачать отрезок", "Download failed"),

        // ffmpeg
        ["ffmpeg.need.title"] = ("Нужен FFmpeg", "FFmpeg is required"),
        ["ffmpeg.need.body"] = ("Для финальной сборки отрезка нужен FFmpeg. Скачать его автоматически (≈ 120 МБ, один раз) в папку данных приложения?\n\nМожно также положить ffmpeg.exe рядом с VodSlicer.exe или указать путь в настройках.", "FFmpeg is needed to finalize the segment. Download it automatically (≈ 120 MB, one-time) into the app's data folder?\n\nYou can also place ffmpeg.exe next to VodSlicer.exe or set its path in Settings."),
        ["ffmpeg.download"] = ("Скачать FFmpeg", "Download FFmpeg"),
        ["ffmpeg.downloading.title"] = ("Загружаю FFmpeg", "Downloading FFmpeg"),
        ["ffmpeg.working"] = ("Скачиваю архив…", "Downloading archive…"),
        ["ffmpeg.extracting"] = ("Распаковываю…", "Extracting…"),
        ["ffmpeg.failed.title"] = ("Не удалось скачать FFmpeg", "Couldn't download FFmpeg"),
        ["ffmpeg.failed.body"] = ("Скачайте FFmpeg вручную (например, с gyan.dev или github.com/BtbN/FFmpeg-Builds), положите ffmpeg.exe рядом с VodSlicer.exe или укажите его в настройках.\n\nОшибка: {0}", "Download FFmpeg manually (e.g. from gyan.dev or github.com/BtbN/FFmpeg-Builds), place ffmpeg.exe next to VodSlicer.exe or set its path in Settings.\n\nError: {0}"),

        // settings flyout
        ["set.title"] = ("Настройки", "Settings"),
        ["set.language"] = ("Язык", "Language"),
        ["set.theme"] = ("Тема", "Theme"),
        ["theme.system"] = ("Как в системе", "Use system setting"),
        ["theme.light"] = ("Светлая", "Light"),
        ["theme.dark"] = ("Тёмная", "Dark"),
        ["set.threads"] = ("Потоки загрузки", "Download threads"),
        ["set.trim"] = ("Точность обрезки", "Trim precision"),
        ["trim.exact"] = ("Точная", "Exact"),
        ["trim.safe"] = ("Безопасная", "Safe"),
        ["trim.exact.desc"] = ("Точные границы, погрешность до кадра", "Exact boundaries, frame-accurate"),
        ["trim.safe.desc"] = ("По границам фрагментов Twitch: быстрее, но ± пара секунд", "Snaps to Twitch fragment boundaries: faster, but ± a couple of seconds"),
        ["set.folder"] = ("Папка сохранения", "Save folder"),
        ["folder.reset"] = ("Сбросить", "Reset"),
        ["set.ffmpeg"] = ("FFmpeg", "FFmpeg"),
        ["ffmpeg.found"] = ("Найден: {0}", "Found: {0}"),
        ["ffmpeg.missing"] = ("Не найден — скачается при первой нарезке", "Not found — will be downloaded on the first cut"),
        ["set.about"] = ($"VodSlicer {AppVersion} · на основе TwitchDownloaderCore (MIT)", $"VodSlicer {AppVersion} · powered by TwitchDownloaderCore (MIT)"),
    };

    public static string Lang { get; private set; } = "ru";

    public static CultureInfo Culture => Lang == "ru" ? CultureInfo.GetCultureInfo("ru-RU") : CultureInfo.GetCultureInfo("en-US");

    public static bool IsRu => Lang == "ru";

    public static void SetLanguage(string lang)
    {
        Lang = string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ru";
    }

    public static string T(string key) => Strings.TryGetValue(key, out var v) ? (Lang == "ru" ? v.Ru : v.En) : key;

    public static string F(string key, params object?[] args) => string.Format(Culture, T(key), args);

    /* ---------- formatting helpers ---------- */

    private static string U(string ru, string en) => Lang == "ru" ? ru : en;

    public static string FmtClock(long totalSeconds)
    {
        totalSeconds = Math.Max(0, totalSeconds);
        var h = totalSeconds / 3600;
        var m = totalSeconds % 3600 / 60;
        var s = totalSeconds % 60;
        return $"{h:00}:{m:00}:{s:00}";
    }

    /// <summary>Compact duration: "33:32" or "1:02:03".</summary>
    public static string FmtDur(long totalSeconds)
    {
        totalSeconds = Math.Max(0, totalSeconds);
        var h = totalSeconds / 3600;
        var m = totalSeconds % 3600 / 60;
        var s = totalSeconds % 60;
        return h > 0 ? $"{h}:{m:00}:{s:00}" : $"{m:00}:{s:00}";
    }

    public static string FmtSize(long bytes)
    {
        if (bytes < 0) bytes = 0;
        var c = Culture;
        if (bytes >= 1_000_000_000L) return (bytes / 1e9).ToString("0.00", c) + U(" ГБ", " GB");
        var mb = bytes / 1e6;
        if (mb >= 100) return mb.ToString("0", c) + U(" МБ", " MB");
        if (mb >= 1) return mb.ToString("0.0", c) + U(" МБ", " MB");
        var kb = bytes / 1e3;
        if (kb >= 1) return kb.ToString("0", c) + U(" КБ", " KB");
        return bytes + U(" Б", " B");
    }

    public static string FmtSpeed(double bytesPerSecond)
    {
        var c = Culture;
        if (bytesPerSecond >= 1_000_000) return (bytesPerSecond / 1e6).ToString("0.0", c) + U(" МБ/с", " MB/s");
        if (bytesPerSecond >= 1000) return (bytesPerSecond / 1e3).ToString("0", c) + U(" КБ/с", " KB/s");
        return bytesPerSecond.ToString("0", c) + U(" Б/с", " B/s");
    }

    public static string FmtEta(double seconds)
    {
        var total = (long)Math.Round(Math.Max(0, seconds));
        if (total >= 3600)
        {
            var h = total / 3600;
            var m = total % 3600 / 60;
            return U($"{h} ч {m:00} мин", $"{h} h {m:00} min");
        }
        if (total >= 60)
        {
            var m = total / 60;
            var s = total % 60;
            return U($"{m} мин {s} с", $"{m} min {s} s");
        }
        return U($"{total} с", $"{total} s");
    }

    public static string FmtViews(int views)
    {
        var c = Culture;
        if (views >= 1_000_000) return (views / 1e6).ToString("0.#", c) + U(" млн", "M");
        if (views >= 1_000) return (views / 1e3).ToString("0.#", c) + U(" тыс.", "K");
        return views.ToString("N0", c);
    }

    public static string FmtDate(DateTimeOffset value)
    {
        var local = value.ToLocalTime();
        var text = local.ToString("d MMM yyyy", Culture);
        return text.Replace(" г.", "");
    }

    public static string FmtPercent(int percent) => $"{Math.Clamp(percent, 0, 100)}%";
}
