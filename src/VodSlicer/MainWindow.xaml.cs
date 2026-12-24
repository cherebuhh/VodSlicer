using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using TwitchDownloaderCore;
using TwitchDownloaderCore.Models;
using TwitchDownloaderCore.Options;
using TwitchDownloaderCore.Tools;
using VodSlicer.Services;
using Windows.Graphics;
using Windows.System;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace VodSlicer;

public sealed partial class MainWindow : Window
{
    private enum UiState
    {
        Empty,
        Loading,
        Ready,
        Downloading,
        Done,
    }

    private static readonly int[] ThreadOptions = [1, 2, 3, 4, 6, 8];

    private readonly AppSettings _settings = AppSettings.Load();
    private readonly UISettings _uiSettings = new();

    private AppWindow _appWindow = null!;
    private bool _windowActive = true;

    private UiState _state = UiState.Empty;
    private VodInfo? _vod;
    private QualityOption? _quality;
    private int _startSec;
    private int _endSec;

    private bool _isLoading;
    private bool _cancelling;
    private bool _suppressTimeEvents;
    private bool _suppressQualityEvent;
    private bool _flyoutSyncing;
    private bool _settingsInitialized;

    private string? _thumbBaseUrl;
    private bool _thumbTriedFallback;
    private string? _lastSavedPath;

    private CancellationTokenSource? _fetchCts;
    private CancellationTokenSource? _downloadCts;

    public MainWindow()
    {
        InitializeComponent();
        ConfigureWindow();
        HookWindowEvents();

        Loc.SetLanguage(_settings.ResolveLanguage());
        InitSettingsControls();
        ApplyLanguage();
        ApplyTheme();
        SetState(UiState.Empty);
    }

    /* ================= window chrome ================= */

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    private void ConfigureWindow()
    {
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        SystemBackdrop = new MicaBackdrop();
        if (!MicaController.IsSupported())
        {
            // Windows 10 fallback: solid window background instead of Mica.
            Root.Background = (Brush)Application.Current.Resources["ApplicationPageBackgroundThemeBrush"];
        }

        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
        _appWindow = AppWindow.GetFromWindowId(windowId);

        try
        {
            _appWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        }
        catch
        {
            // Older Windows builds don't support the tall caption buttons; the standard ones still fit.
        }

        // 1120 × 760 DIPs, centred on the work area.
        var dpi = GetDpiForWindow(hwnd);
        if (dpi == 0) dpi = 96;
        var scale = dpi / 96.0;
        var width = (int)Math.Round(1120 * scale);
        var height = (int)Math.Round(760 * scale);
        var work = DisplayArea.GetFromWindowId(windowId, DisplayAreaFallback.Primary).WorkArea;
        width = Math.Min(width, work.Width);
        height = Math.Min(height, work.Height);
        _appWindow.MoveAndResize(new RectInt32(
            work.X + (work.Width - width) / 2,
            work.Y + (work.Height - height) / 2,
            width,
            height));
    }

    private void HookWindowEvents()
    {
        Root.ActualThemeChanged += (_, _) => UpdateChrome();
        Root.Loaded += (_, _) => UrlBox.Focus(FocusState.Programmatic);

        Activated += (_, args) =>
        {
            _windowActive = args.WindowActivationState != WindowActivationState.Deactivated;
            UpdateCaptionColors();
        };

        Closed += (_, _) =>
        {
            _fetchCts?.Cancel();
            _downloadCts?.Cancel();
            _uiSettings.ColorValuesChanged -= OnColorValuesChanged;
        };

        _uiSettings.ColorValuesChanged += OnColorValuesChanged;
    }

    private void OnColorValuesChanged(UISettings sender, object args)
    {
        // Raised on a background thread when the user picks another Windows accent colour.
        DispatcherQueue.TryEnqueue(UpdateAccentBrushes);
    }

    private void UpdateChrome()
    {
        UpdateCaptionColors();
        UpdateAccentBrushes();
    }

    private void UpdateCaptionColors()
    {
        try
        {
            var bar = _appWindow.TitleBar;
            var dark = Root.ActualTheme == ElementTheme.Dark;
            var foreground = dark ? Colors.White : Colors.Black;

            bar.ButtonBackgroundColor = Colors.Transparent;
            bar.ButtonInactiveBackgroundColor = Colors.Transparent;
            bar.ButtonForegroundColor = Color.FromArgb((byte)(_windowActive ? 255 : 130), foreground.R, foreground.G, foreground.B);
            bar.ButtonInactiveForegroundColor = Color.FromArgb(130, foreground.R, foreground.G, foreground.B);
            bar.ButtonHoverForegroundColor = foreground;
            bar.ButtonPressedForegroundColor = Color.FromArgb(190, foreground.R, foreground.G, foreground.B);
        }
        catch
        {
            // Window chrome customisation is best-effort (not supported on Windows 10).
        }
    }

    private static double LinearChannel(byte channel)
    {
        var v = channel / 255.0;
        return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }

    private static double Luminance(Color c) => 0.2126 * LinearChannel(c.R) + 0.7152 * LinearChannel(c.G) + 0.0722 * LinearChannel(c.B);

    private static Color Rgb(byte r, byte g, byte b, byte a = 255) => Color.FromArgb(a, r, g, b);

    /// <summary>
    /// Selected text is painted in white (TextOnAccentFillColorSelectedTextBrush), so the selection highlight must
    /// stay dark enough for it. Starts from the Windows accent and, when that colour is too light (white/pastel
    /// accents), darkens it along the same hue until white text is readable again.
    /// </summary>
    private static Color SelectionHighlight(Color accent, bool dark, double minContrast = 4.5)
    {
        static double ContrastWithWhite(Color c) => 1.05 / (Luminance(c) + 0.05);

        Color candidate;
        if (ContrastWithWhite(accent) >= minContrast)
        {
            candidate = accent;
        }
        else
        {
            double lo = 0.0, hi = 1.0;
            for (var i = 0; i < 24; i++)
            {
                var mid = (lo + hi) / 2;
                var c = Rgb((byte)Math.Round(accent.R * mid), (byte)Math.Round(accent.G * mid), (byte)Math.Round(accent.B * mid));
                if (ContrastWithWhite(c) >= minContrast) lo = mid;
                else hi = mid;
            }
            candidate = Rgb((byte)Math.Round(accent.R * lo), (byte)Math.Round(accent.G * lo), (byte)Math.Round(accent.B * lo));
        }

        // On the dark theme the selection must also stand out from the dark field: a near-black accent would
        // otherwise paint an invisible highlight, so fall back to a neutral grey.
        return dark && Luminance(candidate) < 0.08 ? Rgb(118, 118, 118) : candidate;
    }

    /// <summary>Updates a brush from the accent palette declared in App.xaml.</summary>
    private static void SetAccentBrush(string key, Color color, double opacity = 1.0)
    {
        if (Application.Current.Resources.TryGetValue(key, out var resource) && resource is SolidColorBrush brush)
        {
            brush.Color = color;
            brush.Opacity = opacity;
        }
    }

    private Color ReadSystemColor(UIColorType type, Color fallback)
    {
        try
        {
            var c = _uiSettings.GetColorValue(type);
            return c.A == 0 ? fallback : Color.FromArgb(255, c.R, c.G, c.B);
        }
        catch
        {
            return fallback;
        }
    }

    /// <summary>
    /// Rebuilds the accent palette (App.xaml) from the Windows accent ramp for the current theme, using the same
    /// mapping as WinUI itself: fills take AccentDark1 on the light theme and AccentLight2 on the dark theme,
    /// accent text takes Dark2/Dark3/Dark1 and Light3/Light3/Light2. If that fill could not carry readable text
    /// (a near-white accent on the light theme, or a near-black accent on the dark theme), a contrast-safe
    /// monochrome "ink"/"paper" palette replaces it, so accent buttons and highlights always stay legible.
    /// </summary>
    private void UpdateAccentBrushes()
    {
        try
        {
            var dark = Root.ActualTheme == ElementTheme.Dark;

            // OS-computed accent ramp; the stock Windows blue ramp is the fallback.
            var accent = ReadSystemColor(UIColorType.Accent, Rgb(0x00, 0x78, 0xD4));
            var light2 = ReadSystemColor(UIColorType.AccentLight2, Rgb(0x76, 0xB9, 0xED));
            var light3 = ReadSystemColor(UIColorType.AccentLight3, Rgb(0xA6, 0xD8, 0xFF));
            var dark1 = ReadSystemColor(UIColorType.AccentDark1, Rgb(0x00, 0x5A, 0x9E));
            var dark2 = ReadSystemColor(UIColorType.AccentDark2, Rgb(0x00, 0x42, 0x75));
            var dark3 = ReadSystemColor(UIColorType.AccentDark3, Rgb(0x00, 0x26, 0x42));

            Color fill, textPrimary, textSecondary, textTertiary, soft, attention;
            var adjusted = false;

            if (dark)
            {
                // Dark theme: light fill with dark text, light accent text.
                SetAccentBrush("TextOnAccentFillColorPrimaryBrush", Rgb(0, 0, 0));
                SetAccentBrush("TextOnAccentFillColorSecondaryBrush", Rgb(0, 0, 0, 0x80));
                SetAccentBrush("TextOnAccentFillColorDisabledBrush", Rgb(255, 255, 255, 0x87));
                SetAccentBrush("TextOnAccentFillColorSelectedTextBrush", Rgb(255, 255, 255));
                SetAccentBrush("AccentFillColorDisabledBrush", Rgb(255, 255, 255, 0x28));
                SetAccentBrush("AccentTextFillColorDisabledBrush", Rgb(255, 255, 255, 0x5D));

                if (Luminance(light2) < 0.14)
                {
                    // Near-black accent → "paper" palette.
                    adjusted = true;
                    fill = Rgb(242, 242, 242);
                    attention = fill;
                    textPrimary = fill;
                    textSecondary = fill;
                    textTertiary = Rgb(214, 214, 214);
                    soft = fill;
                }
                else
                {
                    fill = light2;
                    attention = light2;
                    textPrimary = light3;
                    textSecondary = light3;
                    textTertiary = light2;
                    soft = light3;
                }
            }
            else
            {
                // Light theme: dark fill with white text, dark accent text.
                SetAccentBrush("TextOnAccentFillColorPrimaryBrush", Rgb(255, 255, 255));
                SetAccentBrush("TextOnAccentFillColorSecondaryBrush", Rgb(255, 255, 255, 0xB3));
                SetAccentBrush("TextOnAccentFillColorDisabledBrush", Rgb(255, 255, 255));
                SetAccentBrush("TextOnAccentFillColorSelectedTextBrush", Rgb(255, 255, 255));
                SetAccentBrush("AccentFillColorDisabledBrush", Rgb(0, 0, 0, 0x37));
                SetAccentBrush("AccentTextFillColorDisabledBrush", Rgb(0, 0, 0, 0x5C));

                if (Luminance(dark1) > 0.55)
                {
                    // Near-white accent → "ink" palette.
                    adjusted = true;
                    fill = Rgb(28, 28, 28);
                    attention = fill;
                    textPrimary = Rgb(20, 20, 20);
                    textSecondary = Rgb(10, 10, 10);
                    textTertiary = Rgb(28, 28, 28);
                    soft = fill;
                }
                else
                {
                    fill = dark1;
                    attention = accent;
                    textPrimary = dark2;
                    textSecondary = dark3;
                    textTertiary = dark1;
                    soft = dark2;
                }
            }

            SetAccentBrush("AccentFillColorDefaultBrush", fill);
            SetAccentBrush("AccentFillColorSecondaryBrush", fill, 0.9);
            SetAccentBrush("AccentFillColorTertiaryBrush", fill, 0.8);
            // Text selection always carries white glyphs, so it uses a contrast-safe copy of the accent instead
            // of the accent fill used by buttons.
            var selection = SelectionHighlight(accent, dark);
            SetAccentBrush("AccentFillColorSelectedTextBackgroundBrush", selection);
            SetAccentBrush("TextSelectionHighlightBrush", selection);
            SetAccentBrush("SystemFillColorAttentionBrush", attention);
            SetAccentBrush("AccentTextFillColorPrimaryBrush", textPrimary);
            SetAccentBrush("AccentTextFillColorSecondaryBrush", textSecondary);
            SetAccentBrush("AccentTextFillColorTertiaryBrush", textTertiary);

            // Tinted surface behind the "Auto-numbering" pill.
            if (Root.Resources.TryGetValue("AccentSoftBrush", out var resource) && resource is SolidColorBrush softBrush)
            {
                softBrush.Color = soft;
                softBrush.Opacity = adjusted ? (dark ? 0.16 : 0.10) : (dark ? 0.18 : 0.12);
            }
        }
        catch
        {
            // Keep the static fallback colours from App.xaml.
        }
    }

    private void ApplyTheme()
    {
        Root.RequestedTheme = _settings.Theme switch
        {
            "light" => ElementTheme.Light,
            "dark" => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        UpdateChrome();
    }

    /* ================= settings flyout ================= */

    private void InitSettingsControls()
    {
        foreach (var lang in new[] { "ru", "en" }) LangCombo.Items.Add(new ComboBoxItem { Tag = lang });
        foreach (var theme in new[] { "system", "light", "dark" }) ThemeCombo.Items.Add(new ComboBoxItem { Tag = theme });
        foreach (var threads in ThreadOptions) ThreadsCombo.Items.Add(new ComboBoxItem { Tag = threads, Content = threads.ToString() });
        foreach (var mode in new[] { "exact", "safe" }) TrimCombo.Items.Add(new ComboBoxItem { Tag = mode });
        _settingsInitialized = true;
    }

    private void RefreshSettingsFlyoutItems()
    {
        if (!_settingsInitialized) return;

        ((ComboBoxItem)LangCombo.Items[0]).Content = "Русский";
        ((ComboBoxItem)LangCombo.Items[1]).Content = "English";
        ((ComboBoxItem)ThemeCombo.Items[0]).Content = Loc.T("theme.system");
        ((ComboBoxItem)ThemeCombo.Items[1]).Content = Loc.T("theme.light");
        ((ComboBoxItem)ThemeCombo.Items[2]).Content = Loc.T("theme.dark");
        ((ComboBoxItem)TrimCombo.Items[0]).Content = Loc.T("trim.exact");
        ((ComboBoxItem)TrimCombo.Items[1]).Content = Loc.T("trim.safe");
        TrimDescText.Text = Loc.T(_settings.TrimMode == "safe" ? "trim.safe.desc" : "trim.exact.desc");
        UpdateFolderUi();
        SyncSettingsSelections();
    }

    /// <summary>Keeps both the main folder row and the settings flyout's save-folder section in sync.</summary>
    private void UpdateFolderUi()
    {
        var folder = _settings.ResolveFolder();
        FolderDesc.Text = folder;
        SetFolderValue.Text = folder;
        ToolTipService.SetToolTip(FolderDesc, folder);
        ToolTipService.SetToolTip(SetFolderValue, folder);
        SetFolderResetBtn.Visibility = string.IsNullOrWhiteSpace(_settings.Folder) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Re-selects the items whose text just changed. A closed ComboBox caches the text shown in its selection box,
    /// so changing an item's Content alone would leave the old language visible until the selection is refreshed.
    /// </summary>
    private void SyncSettingsSelections()
    {
        if (!_settingsInitialized) return;

        var wasSyncing = _flyoutSyncing;
        _flyoutSyncing = true;
        try
        {
            var langIndex = Loc.Lang == "ru" ? 0 : 1;
            var themeIndex = _settings.Theme switch { "light" => 1, "dark" => 2, _ => 0 };
            var threadIndex = Array.IndexOf(ThreadOptions, _settings.Threads);
            if (threadIndex < 0) threadIndex = 3; // default: 4 threads
            var trimIndex = _settings.TrimMode == "safe" ? 1 : 0;

            Reselect(LangCombo, langIndex);
            Reselect(ThemeCombo, themeIndex);
            Reselect(ThreadsCombo, threadIndex);
            Reselect(TrimCombo, trimIndex);
        }
        finally
        {
            _flyoutSyncing = wasSyncing;
        }

        static void Reselect(ComboBox combo, int index)
        {
            combo.SelectedIndex = -1;
            combo.SelectedIndex = index;
        }
    }

    private void SettingsFlyout_Opening(object sender, object e)
    {
        if (!_settingsInitialized) return;

        _flyoutSyncing = true;
        try
        {
            RefreshSettingsFlyoutItems();
            UpdateFfmpegStatus();
        }
        finally
        {
            _flyoutSyncing = false;
        }
    }

    private void SettingsCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_flyoutSyncing || !_settingsInitialized) return;
        if (sender is not ComboBox combo) return;

        if (combo == LangCombo && LangCombo.SelectedItem is ComboBoxItem { Tag: string lang })
        {
            _settings.Language = lang;
            Loc.SetLanguage(lang);
            _settings.Save();
            ApplyLanguage();
        }
        else if (combo == ThemeCombo && ThemeCombo.SelectedItem is ComboBoxItem { Tag: string theme })
        {
            _settings.Theme = theme;
            _settings.Save();
            ApplyTheme();
        }
        else if (combo == ThreadsCombo && ThreadsCombo.SelectedItem is ComboBoxItem { Tag: int threads })
        {
            _settings.Threads = threads;
            _settings.Save();
        }
        else if (combo == TrimCombo && TrimCombo.SelectedItem is ComboBoxItem { Tag: string mode })
        {
            _settings.TrimMode = mode;
            _settings.Save();
            TrimDescText.Text = Loc.T(mode == "safe" ? "trim.safe.desc" : "trim.exact.desc");
        }
    }

    private void UpdateFfmpegStatus()
    {
        if (!_settingsInitialized) return;
        var path = FfmpegManager.Find(string.IsNullOrWhiteSpace(_settings.FfmpegPath) ? null : _settings.FfmpegPath);
        SetFfmpegValue.Text = path is null ? Loc.T("ffmpeg.missing") : Loc.F("ffmpeg.found", path);
    }

    /* ================= localization / dynamic UI ================= */

    private void ApplyLanguage()
    {
        ToolTipService.SetToolTip(SettingsBtn, Loc.T("tb.settings"));
        AutomationProperties.SetName(SettingsBtn, Loc.T("tb.settings"));

        PageTitle.Text = Loc.T("page.title");
        PageSub.Text = Loc.T("page.sub");
        UrlBox.PlaceholderText = Loc.T("url.ph");
        AutomationProperties.SetName(UrlBox, Loc.T("url.ph"));
        FetchBtnText.Text = _isLoading ? Loc.T("url.loading") : Loc.T("url.get");
        AutomationProperties.SetName(FetchBtn, FetchBtnText.Text);
        AutomationProperties.SetName(QualityCombo, Loc.T("sec.quality"));
        AutomationProperties.SetName(StartBox, Loc.T("a11y.start"));
        AutomationProperties.SetName(EndBox, Loc.T("a11y.end"));

        VideoBadgeText.Text = Loc.T("video.badge");
        VideoEmptyText.Text = Loc.T("video.empty");
        PropGameCap.Text = Loc.T("prop.game");
        PropViewsCap.Text = Loc.T("prop.views");
        PropLenCap.Text = Loc.T("prop.len");

        EmptyTitle.Text = Loc.T("empty.title");
        EmptySub.Text = Loc.T("empty.sub");

        QualityTitle.Text = Loc.T("sec.quality");
        TrimTitle.Text = Loc.T("sec.trim");
        FolderTitle.Text = Loc.T("sec.folder");
        ChangeFolderText.Text = Loc.T("folder.change");
        AutoNumText.Text = Loc.T("save.auto");

        ProgressTitle.Text = Loc.T("pg.title");
        SpeedCap.Text = Loc.T("pg.speed");
        EtaCap.Text = Loc.T("pg.left");
        DoneCap.Text = Loc.T("pg.done");
        CancelBtnText.Text = _cancelling ? Loc.T("pg.cancelling") : Loc.T("pg.cancel");

        DoneTitle.Text = Loc.T("done.title");
        OpenFileText.Text = Loc.T("done.open");
        ShowFolderText.Text = Loc.T("done.folder");
        MoreBtnText.Text = Loc.T("done.more");

        SetTitle.Text = Loc.T("set.title");
        SetLangLabel.Text = Loc.T("set.language");
        SetThemeLabel.Text = Loc.T("set.theme");
        SetThreadsLabel.Text = Loc.T("set.threads");
        SetTrimLabel.Text = Loc.T("set.trim");
        SetFolderLabel.Text = Loc.T("set.folder");
        SetFolderBtnText.Text = Loc.T("folder.change");
        SetFolderResetText.Text = Loc.T("folder.reset");
        SetFfmpegLabel.Text = Loc.T("set.ffmpeg");
        SetAbout.Text = Loc.T("set.about");

        RefreshSettingsFlyoutItems();
        RefreshDynamicUi();
    }

    private void RefreshDynamicUi()
    {
        if (_vod is null)
        {
            UpdateFolderUi();
            UpdateFfmpegStatus();
            return;
        }

        VideoTitle.Text = _vod.Title;
        StreamerName.Text = _vod.StreamerName;
        AvatarLetter.Text = string.IsNullOrEmpty(_vod.StreamerName) ? "?" : _vod.StreamerName[..1].ToUpper(Loc.Culture);
        VideoDate.Text = Loc.FmtDate(_vod.CreatedAt);
        VideoGame.Text = string.IsNullOrWhiteSpace(_vod.Game) ? Loc.T("game.none") : _vod.Game;
        VideoViews.Text = Loc.FmtViews(_vod.ViewCount);
        VideoDuration.Text = Loc.FmtClock(_vod.LengthSeconds);
        ThumbDuration.Text = Loc.FmtClock(_vod.LengthSeconds);
        UpdateFolderUi();
        UpdateFfmpegStatus();
        RefreshTrimUi(syncInputs: true);
    }

    private void RefreshTrimUi(bool syncInputs, bool rebuildQualityItems = true)
    {
        if (_vod is null) return;

        if (syncInputs)
        {
            _suppressTimeEvents = true;
            try
            {
                StartBox.Text = Loc.FmtClock(_startSec);
                EndBox.Text = Loc.FmtClock(_endSec);
            }
            finally
            {
                _suppressTimeEvents = false;
            }
        }

        if (!Trim.IsDragging) Trim.SetRange(_vod.LengthSeconds, _startSec, _endSec);

        TrimDesc.Text = Loc.F("trim.desc", Loc.FmtDur(_endSec - _startSec), Loc.FmtClock(_vod.LengthSeconds));
        TotalDurCap.Text = Loc.FmtClock(_vod.LengthSeconds);

        if (rebuildQualityItems) RefreshQualityList();
        else UpdateQualityDerived();
    }

    private void RefreshQualityList()
    {
        if (_vod is null || _quality is null) return;

        var selected = _quality;
        var segmentSeconds = Math.Max(0, _endSec - _startSec);

        _suppressQualityEvent = true;
        try
        {
            QualityCombo.Items.Clear();
            var selectedIndex = 0;
            for (var i = 0; i < _vod.Qualities.Count; i++)
            {
                var q = _vod.Qualities[i];
                var estimate = VideoSizeEstimator.EstimateVideoSize(q.BitRate, TimeSpan.FromSeconds(segmentSeconds));
                // "Audio only" is localized here (not baked into the option) so it follows live language switches.
                var display = q.IsAudioOnly ? Loc.T("q.audio") : q.Name;
                var label = estimate > 0 ? $"{display}  ·  ≈ {Loc.FmtSize(estimate)}" : display;
                QualityCombo.Items.Add(new ComboBoxItem { Content = label, Tag = q });
                if (q == selected) selectedIndex = i;
            }
            QualityCombo.SelectedIndex = selectedIndex;
            _quality = _vod.Qualities[selectedIndex];
        }
        finally
        {
            _suppressQualityEvent = false;
        }

        UpdateQualityDerived();
    }

    private void UpdateQualityDerived()
    {
        if (_vod is null || _quality is null) return;

        var segmentSeconds = Math.Max(0, _endSec - _startSec);
        var estimate = VideoSizeEstimator.EstimateVideoSize(_quality.BitRate, TimeSpan.FromSeconds(segmentSeconds));
        QualityDesc.Text = Loc.F("quality.desc", Loc.FmtSize(estimate));
        UpdateNaming(estimate);
    }

    private void UpdateNaming(long estimateBytes)
    {
        if (_vod is null || _quality is null) return;

        var baseName = OutputNaming.BaseName(_vod.Title, _vod.Id);
        var folder = _settings.ResolveFolder();
        var extension = OutputNaming.ExtensionFor(_quality);
        var occupied = OutputNaming.OccupiedNumbers(folder, baseName);
        var next = OutputNaming.NextIndex(occupied);
        var nextName = $"_{next}{extension}";

        FileNameBaseText.Text = baseName;
        FileNameNumRun.Text = "_" + next;
        FileNameExtRun.Text = extension;

        if (occupied.Length == 0)
        {
            NameInfoBar.Message = Loc.F("save.free", nextName);
        }
        else
        {
            string list;
            if (occupied.Length <= 3)
            {
                var parts = occupied.Select(n => $"_{n}").ToArray();
                list = string.Join(", ", parts);
                if (parts.Length > 1)
                {
                    var lastComma = list.LastIndexOf(", ", StringComparison.Ordinal);
                    list = list[..lastComma] + Loc.T("save.and") + list[(lastComma + 2)..];
                }
            }
            else
            {
                list = $"_{occupied[0]}…_{occupied[^1]}";
            }
            NameInfoBar.Message = Loc.F("save.taken", list, nextName);
        }

        DownloadBtnText.Text = estimateBytes > 0 ? Loc.F("dl.buttonSize", Loc.FmtSize(estimateBytes)) : Loc.T("dl.button");
        AutomationProperties.SetName(DownloadBtn, DownloadBtnText.Text);
    }

    private void SetState(UiState state)
    {
        _state = state;

        // The VOD details card stays visible while a segment is being downloaded and on the result screen.
        VideoReal.Visibility = state is UiState.Ready or UiState.Downloading or UiState.Done ? Visibility.Visible : Visibility.Collapsed;
        VideoSkeleton.Visibility = state == UiState.Loading ? Visibility.Visible : Visibility.Collapsed;
        VideoEmpty.Visibility = state == UiState.Empty ? Visibility.Visible : Visibility.Collapsed;

        EmptyPanel.Visibility = state == UiState.Empty ? Visibility.Visible : Visibility.Collapsed;
        FormSkeleton.Visibility = state == UiState.Loading ? Visibility.Visible : Visibility.Collapsed;
        FormPanel.Visibility = state == UiState.Ready ? Visibility.Visible : Visibility.Collapsed;
        ProgressCard.Visibility = state == UiState.Downloading ? Visibility.Visible : Visibility.Collapsed;
        DoneCard.Visibility = state == UiState.Done ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowError(string title, string message)
    {
        ErrorBar.Title = title;
        ErrorBar.Message = message;
        ErrorBar.IsOpen = true;
    }

    /* ================= fetch ================= */

    private void UrlBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter) return;
        e.Handled = true;
        _ = FetchAsync();
    }

    private void UrlBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (ErrorBar.IsOpen && ErrorBar.Title == Loc.T("error.fetch.title")) ErrorBar.IsOpen = false;
    }

    private void FetchBtn_Click(object sender, RoutedEventArgs e) => _ = FetchAsync();

    private async Task FetchAsync()
    {
        if (_state is UiState.Loading or UiState.Downloading) return;

        ErrorBar.IsOpen = false;
        var text = UrlBox.Text?.Trim() ?? string.Empty;
        var id = VodService.ParseVideoId(text);
        if (id <= 0)
        {
            ShowError(Loc.T("error.fetch.title"), Loc.T("error.invalidUrl"));
            return;
        }

        _fetchCts?.Cancel();
        _fetchCts?.Dispose();
        _fetchCts = new CancellationTokenSource();
        var ct = _fetchCts.Token;

        _isLoading = true;
        FetchBtnText.Text = Loc.T("url.loading");
        AutomationProperties.SetName(FetchBtn, FetchBtnText.Text);
        FetchSpinner.IsActive = true;
        FetchSpinner.Visibility = Visibility.Visible;
        FetchBtn.IsEnabled = false;
        UrlBox.IsEnabled = false;
        SetState(UiState.Loading);

        try
        {
            var info = await VodService.FetchAsync(id, ct);
            if (ct.IsCancellationRequested) return;

            _vod = info;
            _quality = info.Qualities[0];
            _startSec = 0;
            _endSec = info.LengthSeconds;
            var urlStart = VodService.TryGetUrlStartSeconds(text);
            if (urlStart is int start && start > 0 && start < info.LengthSeconds) _startSec = start;

            LoadThumbnail(info.ThumbnailUrl);
            SetState(UiState.Ready);
            RefreshDynamicUi();
        }
        catch (OperationCanceledException)
        {
            // Superseded by another fetch or the window is closing.
        }
        catch (VodException ex)
        {
            SetState(_vod is null ? UiState.Empty : UiState.Ready);
            var message = ex.Kind switch
            {
                VodErrorKind.NotFound => Loc.T("error.notFound"),
                VodErrorKind.Restricted => Loc.T("error.restricted"),
                VodErrorKind.Network => Loc.F("error.network", ex.Message),
                _ => Loc.F("error.unknown", ex.Message),
            };
            ShowError(Loc.T("error.fetch.title"), message);
        }
        catch (Exception ex)
        {
            SetState(_vod is null ? UiState.Empty : UiState.Ready);
            ShowError(Loc.T("error.fetch.title"), Loc.F("error.unknown", ex.Message));
        }
        finally
        {
            _isLoading = false;
            FetchBtnText.Text = Loc.T("url.get");
            AutomationProperties.SetName(FetchBtn, FetchBtnText.Text);
            FetchSpinner.IsActive = false;
            FetchSpinner.Visibility = Visibility.Collapsed;
            FetchBtn.IsEnabled = true;
            UrlBox.IsEnabled = true;
        }
    }

    private void LoadThumbnail(string? url)
    {
        _thumbBaseUrl = url;
        ThumbImage.Source = null;
        if (string.IsNullOrWhiteSpace(url)) return;

        // The GQL query asks for a 320×180 preview; Twitch's CDN also serves 640×360 under the same name.
        var hiRes = url.Replace("-320x180", "-640x360", StringComparison.OrdinalIgnoreCase);
        _thumbTriedFallback = hiRes == url;
        try
        {
            ThumbImage.Source = new BitmapImage(new Uri(hiRes));
        }
        catch
        {
            ThumbImage.Source = null;
        }
    }

    private void ThumbImage_ImageFailed(object sender, ExceptionRoutedEventArgs e)
    {
        if (_thumbTriedFallback || string.IsNullOrWhiteSpace(_thumbBaseUrl)) return;
        _thumbTriedFallback = true;
        try
        {
            ThumbImage.Source = new BitmapImage(new Uri(_thumbBaseUrl));
        }
        catch
        {
            ThumbImage.Source = null;
        }
    }

    /* ================= trim controls ================= */

    private static bool TryParseClock(string? text, out int seconds)
    {
        seconds = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var parts = text.Trim().Split(':');
        if (parts.Length is < 2 or > 3) return false;

        foreach (var part in parts)
        {
            if (part.Length is 0 or > 3) return false;
            foreach (var ch in part)
            {
                if (!char.IsAsciiDigit(ch)) return false;
            }
        }

        long h = 0;
        long m;
        long s;
        if (parts.Length == 3)
        {
            h = long.Parse(parts[0]);
            m = long.Parse(parts[1]);
            s = long.Parse(parts[2]);
        }
        else
        {
            m = long.Parse(parts[0]);
            s = long.Parse(parts[1]);
        }

        if (m > 59 || s > 59) return false;
        var total = h * 3600 + m * 60 + s;
        if (total > int.MaxValue) return false;

        seconds = (int)total;
        return true;
    }

    private void TimeBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressTimeEvents || _vod is null) return;
        if (sender is not TextBox box || !TryParseClock(box.Text, out var value)) return;

        if (box == StartBox)
        {
            if (value >= 0 && value < _endSec && value < _vod.LengthSeconds)
            {
                _startSec = value;
                RefreshTrimUi(syncInputs: false);
            }
        }
        else if (box == EndBox)
        {
            if (value > _startSec && value <= _vod.LengthSeconds)
            {
                _endSec = value;
                RefreshTrimUi(syncInputs: false);
            }
        }
    }

    private void TimeBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox box) CommitTimeBox(box);
    }

    private void TimeBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter) return;
        e.Handled = true;
        if (sender is TextBox box) CommitTimeBox(box);
    }

    private void CommitTimeBox(TextBox box)
    {
        if (_vod is null) return;

        var length = _vod.LengthSeconds;
        var valid = TryParseClock(box.Text, out var value);

        if (box == StartBox)
        {
            if (valid && value >= 0 && value < length)
            {
                _startSec = value;
                if (_startSec >= _endSec) _endSec = length; // start moved past the old end → extend to the VOD end
            }
        }
        else if (box == EndBox)
        {
            if (valid && value > _startSec && value <= length)
            {
                _endSec = value;
            }
        }

        // Normalises the text (or reverts an invalid edit).
        RefreshTrimUi(syncInputs: true);
    }

    private void Trim_RangeChanged(object? sender, EventArgs e)
    {
        if (_vod is null) return;

        _startSec = (int)Math.Round(Trim.Start);
        _endSec = (int)Math.Round(Trim.End);
        RefreshTrimUi(syncInputs: true, rebuildQualityItems: !Trim.IsDragging);
    }

    private void Trim_DragCompleted(object? sender, EventArgs e)
    {
        if (_vod is null) return;
        RefreshQualityList();
    }

    private void QualityCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressQualityEvent) return;
        if (QualityCombo.SelectedItem is ComboBoxItem { Tag: QualityOption quality })
        {
            _quality = quality;
            UpdateQualityDerived();
        }
    }

    private async void ChangeFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_state is UiState.Loading or UiState.Downloading) return;

        try
        {
            var picker = new Windows.Storage.Pickers.FolderPicker
            {
                SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.VideosLibrary,
            };
            picker.FileTypeFilter.Add("*");
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

            var folder = await picker.PickSingleFolderAsync();
            if (folder is null) return;

            _settings.Folder = folder.Path;
            _settings.Save();
            RefreshDynamicUi();
            UpdateFolderUi();
        }
        catch (Exception ex)
        {
            ShowError(Loc.T("sec.folder"), ex.Message);
        }
    }

    private void ResetFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_state is UiState.Loading or UiState.Downloading) return;

        _settings.Folder = "";
        _settings.Save();
        RefreshDynamicUi();
        UpdateFolderUi();
    }

    /* ================= download ================= */

    private void DownloadBtn_Click(object sender, RoutedEventArgs e) => _ = StartDownloadAsync();

    private async Task StartDownloadAsync()
    {
        if (_state != UiState.Ready || _vod is null || _quality is null) return;

        var vod = _vod;
        var quality = _quality;
        var length = vod.LengthSeconds;
        ErrorBar.IsOpen = false;

        if (length < 1 || _startSec < 0 || _endSec > length || _endSec <= _startSec)
        {
            RefreshTrimUi(syncInputs: true);
            return;
        }

        DownloadBtn.IsEnabled = false;
        string? ffmpeg;
        try
        {
            ffmpeg = await EnsureFfmpegAsync();
        }
        finally
        {
            DownloadBtn.IsEnabled = true;
        }

        if (ffmpeg is null || _state != UiState.Ready) return;

        var folder = _settings.ResolveFolder();
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex)
        {
            ShowError(Loc.T("dl.error.title"), ex.Message);
            return;
        }

        var baseName = OutputNaming.BaseName(vod.Title, vod.Id);
        var extension = OutputNaming.ExtensionFor(quality);
        var index = OutputNaming.NextIndex(OutputNaming.OccupiedNumbers(folder, baseName));
        var plannedPath = OutputNaming.BuildPath(folder, baseName, index, extension);
        var segmentSeconds = _endSec - _startSec;
        var estimateBytes = VideoSizeEstimator.EstimateVideoSize(quality.BitRate, TimeSpan.FromSeconds(segmentSeconds));

        var actualPath = plannedPath;
        var options = new VideoDownloadOptions
        {
            Id = vod.Id,
            Quality = quality.Name,
            Filename = plannedPath,
            TrimBeginning = _startSec > 0,
            TrimBeginningTime = TimeSpan.FromSeconds(_startSec),
            TrimEnding = _endSec < length,
            TrimEndingTime = TimeSpan.FromSeconds(_endSec),
            TrimMode = _settings.TrimMode == "safe" ? VideoTrimMode.Safe : VideoTrimMode.Exact,
            DownloadThreads = Math.Clamp(_settings.Threads, 1, 16),
            ThrottleKib = -1,
            Oauth = "",
            FfmpegPath = ffmpeg,
            TempFolder = Path.Combine(Path.GetTempPath(), "VodSlicer"),
            FileCollisionCallback = _ =>
            {
                // Someone created the planned file between the check and the claim — take the next number.
                var resolved = OutputNaming.ResolveCollision(folder, baseName, extension);
                actualPath = resolved.FullName;
                return resolved;
            },
        };

        _downloadCts?.Dispose();
        _downloadCts = new CancellationTokenSource();
        var ct = _downloadCts.Token;
        _cancelling = false;

        ProgressFile.Text = Path.GetFileName(plannedPath);
        ProgressPct.Text = "0%";
        ProgressPhase.Text = Loc.T("pg.phase.preparing");
        JobBar.Value = 0;
        JobRing.IsActive = true;
        SpeedVal.Text = "—";
        EtaVal.Text = "—";
        DoneVal.Text = "—";
        CancelBtn.IsEnabled = true;
        CancelBtnText.Text = Loc.T("pg.cancel");

        UrlBox.IsEnabled = false;
        FetchBtn.IsEnabled = false;
        DownloadBtn.IsEnabled = false;
        SetState(UiState.Downloading);

        var progress = new DownloadTaskProgress(estimateBytes, p => DispatcherQueue.TryEnqueue(() => ApplyProgress(p)));
        Exception? failure = null;

        try
        {
            var downloader = new VideoDownloader(options, progress);
            await Task.Run(() => downloader.DownloadAsync(ct), ct);
        }
        catch (OperationCanceledException)
        {
            // User cancelled.
        }
        catch (Exception ex)
        {
            failure = ex;
        }
        finally
        {
            JobRing.IsActive = false;
            CancelBtn.IsEnabled = true;
            UrlBox.IsEnabled = true;
            FetchBtn.IsEnabled = true;
            DownloadBtn.IsEnabled = true; // the button lives in the hidden form view; ready for the next attempt
        }

        if (_cancelling || ct.IsCancellationRequested)
        {
            _cancelling = false;
            SetState(UiState.Ready);
            RefreshDynamicUi();
            return;
        }

        if (failure is not null)
        {
            SetState(UiState.Ready);
            RefreshDynamicUi();
            ShowError(Loc.T("dl.error.title"), BuildDownloadError(failure, progress));
            return;
        }

        // Success
        var file = new FileInfo(actualPath);
        _lastSavedPath = file.FullName;
        DoneFile.Text = file.FullName;
        var occupied = OutputNaming.OccupiedNumbers(folder, baseName);
        var nextName = $"{baseName}_{OutputNaming.NextIndex(occupied)}{extension}";
        DoneNext.Text = Loc.F("done.next", nextName);
        OpenFileBtn.IsEnabled = file.Exists;
        ShowFolderBtn.IsEnabled = file.Exists;
        SetState(UiState.Done);
    }

    private static string BuildDownloadError(Exception exception, DownloadTaskProgress progress)
    {
        var message = exception.Message;
        if (exception is AggregateException aggregate && aggregate.InnerException is { } inner)
        {
            message = inner.Message;
        }

        var lastError = progress.LastError;
        if (!string.IsNullOrWhiteSpace(lastError) && !message.Contains(lastError, StringComparison.Ordinal))
        {
            message = $"{message}{Environment.NewLine}{lastError}";
        }

        return message;
    }

    private void ApplyProgress(JobProgress p)
    {
        if (_state != UiState.Downloading) return;

        JobBar.Value = Math.Clamp(p.OverallPercent, 0, 100);
        ProgressPct.Text = Loc.FmtPercent((int)Math.Round(p.OverallPercent));
        ProgressPhase.Text = p.Phase switch
        {
            DownloadPhase.Preparing => Loc.T("pg.phase.preparing"),
            DownloadPhase.Downloading => Loc.T("pg.phase.downloading"),
            DownloadPhase.Verifying => Loc.T("pg.phase.verifying"),
            DownloadPhase.Redownloading => Loc.T("pg.phase.redownloading"),
            DownloadPhase.Finalizing => Loc.T("pg.phase.finalizing"),
            _ => string.Empty,
        };

        SpeedVal.Text = p.SpeedBytesPerSec is double speed ? Loc.FmtSpeed(speed) : "—";
        EtaVal.Text = p.EtaSeconds is double eta ? "≈ " + Loc.FmtEta(eta) : "—";

        if (p.EstimatedTotalBytes <= 0 || p.Phase == DownloadPhase.Preparing)
        {
            DoneVal.Text = "—";
        }
        else if (p.Phase == DownloadPhase.Downloading)
        {
            DoneVal.Text = Loc.F("pg.of", Loc.FmtSize(p.EstimatedDoneBytes), Loc.FmtSize(p.EstimatedTotalBytes));
        }
        else
        {
            DoneVal.Text = "≈ " + Loc.FmtSize(p.EstimatedTotalBytes);
        }
    }

    private void CancelBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_downloadCts is null || _cancelling) return;

        _cancelling = true;
        CancelBtn.IsEnabled = false;
        CancelBtnText.Text = Loc.T("pg.cancelling");
        ProgressPhase.Text = Loc.T("pg.cancelling");
        _downloadCts.Cancel();
    }

    /* ================= FFmpeg on demand ================= */

    private async Task<string?> EnsureFfmpegAsync()
    {
        var existing = FfmpegManager.Find(string.IsNullOrWhiteSpace(_settings.FfmpegPath) ? null : _settings.FfmpegPath);
        if (existing is not null) return existing;

        var offer = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = Loc.T("ffmpeg.need.title"),
            Content = new TextBlock { Text = Loc.T("ffmpeg.need.body"), TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = Loc.T("ffmpeg.download"),
            CloseButtonText = Loc.T("common.cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        if (await offer.ShowAsync() != ContentDialogResult.Primary) return null;

        var statusText = new TextBlock { Text = Loc.T("ffmpeg.working"), TextWrapping = TextWrapping.Wrap };
        var progressBar = new ProgressBar { Minimum = 0, Maximum = 1, Value = 0 };
        var panel = new StackPanel { Spacing = 12, Width = 360 };
        panel.Children.Add(statusText);
        panel.Children.Add(progressBar);

        using var cts = new CancellationTokenSource();
        var finished = false;
        var userClosed = false;

        var progressDialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = Loc.T("ffmpeg.downloading.title"),
            Content = panel,
            CloseButtonText = Loc.T("common.cancel"),
        };
        progressDialog.Closing += (_, _) =>
        {
            if (!finished)
            {
                userClosed = true;
                cts.Cancel();
            }
        };

        var showOperation = progressDialog.ShowAsync();
        string? result = null;
        Exception? error = null;

        try
        {
            var progress = new Progress<FfmpegProgress>(p =>
            {
                if (p.Stage == FfmpegStage.Extracting)
                {
                    progressBar.IsIndeterminate = true;
                    statusText.Text = Loc.T("ffmpeg.extracting");
                }
                else if (p.Total is long total && total > 0)
                {
                    progressBar.IsIndeterminate = false;
                    progressBar.Value = Math.Clamp((double)p.Received / total, 0, 1);
                    statusText.Text = $"{Loc.T("ffmpeg.working")} {Loc.FmtSize(p.Received)} / {Loc.FmtSize(total)}";
                }
            });

            result = await FfmpegManager.DownloadAsync(progress, cts.Token);
        }
        catch (OperationCanceledException)
        {
            // Cancelled by the user.
        }
        catch (Exception ex)
        {
            error = ex;
        }

        finished = true;
        if (!userClosed)
        {
            try { progressDialog.Hide(); } catch { /* already closed */ }
        }
        try { await showOperation; } catch { /* dialog host torn down */ }

        if (result is not null)
        {
            _settings.FfmpegPath = result;
            _settings.Save();
            UpdateFfmpegStatus();
            return result;
        }

        if (error is not null && !userClosed)
        {
            var failureDialog = new ContentDialog
            {
                XamlRoot = Root.XamlRoot,
                Title = Loc.T("ffmpeg.failed.title"),
                Content = new TextBlock { Text = Loc.F("ffmpeg.failed.body", error.Message), TextWrapping = TextWrapping.Wrap },
                CloseButtonText = Loc.T("common.close"),
            };
            await failureDialog.ShowAsync();
        }

        return null;
    }

    /* ================= done view ================= */

    private void OpenFileBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_lastSavedPath is null || !File.Exists(_lastSavedPath)) return;
        try
        {
            Process.Start(new ProcessStartInfo(_lastSavedPath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowError(Loc.T("done.title"), ex.Message);
        }
    }

    private void ShowFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_lastSavedPath is null || !File.Exists(_lastSavedPath)) return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_lastSavedPath}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowError(Loc.T("done.title"), ex.Message);
        }
    }

    private void MoreBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_vod is null) return;
        SetState(UiState.Ready);
        RefreshDynamicUi();
    }
}
