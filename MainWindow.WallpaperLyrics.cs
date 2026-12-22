using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Controls the native WebView2 Desktop Lyrics Wallpaper embedded strictly behind desktop icons.
/// </summary>
public partial class MainWindow
{
    private WebWallpaperHost? _webWallpaper;
    private DispatcherTimer? _webWallpaperTimer;
    private DispatcherTimer? _webWallpaperZTimer;
    private bool _wallpaperUiSync;
    private bool _wallpaperHidIcons;
    private bool _wallpaperIconsWereVisible = true;
    private BitmapSource? _cachedArtRef;
    private string _cachedArtDataUri = "";
    private string[] _cachedPalette = ["#6366F1", "#3B82F6", "#A855F7", "#E4E4E7"];
    private string? _lastSentCoverUri;
    private string? _lastSentLinesSig;
    private string? _lastSentIdleSig;

    private static readonly (string Id, string Name, bool IsMusic)[] WallpaperStyles =
    [
        ("aura", "Aura", false),
        ("kinetic", "Kinetic", false),
        ("wordbyword", "Word by Word", false),
        ("lens", "Lens", false),
        ("spotlight", "Spotlight", false),
        ("typewriter", "Typewriter", false),
        ("split", "Split", false),
        ("vinyl", "Vinyl", true),
        ("sleeve", "Sleeve", true),
        ("cassette", "Cassette", true),
        ("cd", "CD Case", true),
        ("classic", "Classic", true),
        ("poster", "Poster", true),
        ("spectrum", "Spectrum", true),
    ];

    private static string NormalizeWallpaperStyle(string? s)
    {
        if (s != null)
            foreach (var st in WallpaperStyles)
                if (st.Id == s) return s;
        return "aura";
    }

    private static string NormalizeWallpaperBgMode(string? s) =>
        s is "black" or "dark" or "album" ? s : "album";

    private static string NormalizeWallpaperTextSize(string? s) =>
        s is "small" or "large" ? s : "normal";

    private void SyncWallpaperIcons(bool active)
    {
        bool wantHide = active && _settings.WallpaperHideIcons && !_settings.CleanDesktop;
        if (wantHide && !_wallpaperHidIcons)
        {
            _wallpaperIconsWereVisible = CleanDesktop.IconsVisible;
            _wallpaperHidIcons = true;
            CleanDesktop.IconsVisible = false;
        }
        else if (!wantHide && _wallpaperHidIcons)
        {
            _wallpaperHidIcons = false;
            if (!_settings.CleanDesktop) CleanDesktop.IconsVisible = _wallpaperIconsWereVisible;
        }
    }

    private void ToggleWallpaperLyrics()
    {
        if (_webWallpaper is { IsActive: true })
            StopWallpaperLyrics(save: true);
        else
            StartWallpaperLyrics(save: true);
    }

    private async void StartWallpaperLyrics(bool save = true)
    {
        if (_webWallpaper is { IsActive: true })
        {
            if (save) { _settings.WallpaperLyrics = true; _settings.Save(); }
            SyncWallpaperIcons(true);
            RefreshWallpaperLyricsUi();
            VizControl();
            return;
        }

        _webWallpaper = new WebWallpaperHost();
        _lastSentCoverUri = null;
        _lastSentLinesSig = null;
        _lastSentIdleSig = null;
        _webWallpaper.Ready += () =>
        {
            _lastSentCoverUri = null;
            _lastSentLinesSig = null;
            _lastSentIdleSig = null;
            PushWallpaperLyricsTick(null, EventArgs.Empty);
            _ = Task.Delay(3500).ContinueWith(_ => MemoryTrim.Trim(force: true));
        };
        bool ok = await _webWallpaper.StartAsync();
        if (!ok)
        {
            _webWallpaper.Dispose();
            _webWallpaper = null;
            SyncWallpaperIcons(false);
            RefreshWallpaperLyricsUi();
            return;
        }

        if (save) { _settings.WallpaperLyrics = true; _settings.Save(); }
        SyncWallpaperIcons(true);

        _webWallpaperTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _webWallpaperTimer.Tick -= PushWallpaperLyricsTick;
        _webWallpaperTimer.Tick += PushWallpaperLyricsTick;
        _webWallpaperTimer.Start();

        _webWallpaperZTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _webWallpaperZTimer.Tick -= ReconcileWallpaperTick;
        _webWallpaperZTimer.Tick += ReconcileWallpaperTick;
        _webWallpaperZTimer.Start();

        PushWallpaperLyricsTick(null, EventArgs.Empty);
        RefreshWallpaperLyricsUi();
        VizControl();
    }

    private void StopWallpaperLyrics(bool save = true)
    {
        _webWallpaperTimer?.Stop();
        _webWallpaperZTimer?.Stop();
        _webWallpaper?.Dispose();
        _webWallpaper = null;
        SyncWallpaperIcons(false);
        if (save) { _settings.WallpaperLyrics = false; _settings.Save(); }
        RefreshWallpaperLyricsUi();
        VizControl();
        MemoryTrim.Trim(force: true);
    }

    private void SetWallpaperLyricsStyle(string style)
    {
        style = NormalizeWallpaperStyle(style);
        _settings.WallpaperLyricsStyle = style;
        _settings.Save();
        if (_webWallpaper is not { IsActive: true })
            StartWallpaperLyrics(save: true);
        else
        {
            PushWallpaperLyricsTick(null, EventArgs.Empty);
            RefreshWallpaperLyricsUi();
            VizControl();
        }
    }

    private void RefreshWallpaperLyricsUi()
    {
        if (MusicBgLyricsSwitch == null) return;
        _wallpaperUiSync = true;
        try
        {
            if (MusicBgStyleBox.Items.Count == 0)
            {
                foreach (var st in WallpaperStyles)
                    MusicBgStyleBox.Items.Add(st.Name);
            }

            bool on = _webWallpaper is { IsActive: true };
            string style = NormalizeWallpaperStyle(_settings.WallpaperLyricsStyle);
            string bgMode = NormalizeWallpaperBgMode(_settings.WallpaperBgMode);
            string textSize = NormalizeWallpaperTextSize(_settings.WallpaperTextSize);

            MusicBgLyricsSwitch.IsChecked = on;
            WallpaperLyricsSwitch.IsChecked = on;
            WallpaperHideIconsSwitch.IsChecked = _settings.WallpaperHideIcons;

            int idx = Array.FindIndex(WallpaperStyles, x => x.Id == style);
            MusicBgStyleBox.SelectedIndex = Math.Max(0, idx);

            WallpaperBgBlack.IsChecked = bgMode == "black";
            WallpaperBgDark.IsChecked = bgMode == "dark";
            WallpaperBgAlbum.IsChecked = bgMode == "album";

            WallpaperSizeSmall.IsChecked = textSize == "small";
            WallpaperSizeNormal.IsChecked = textSize == "normal";
            WallpaperSizeLarge.IsChecked = textSize == "large";

            void MarkCard(System.Windows.Controls.Border card, bool selected)
            {
                if (selected) card.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty, "Accent");
                else card.BorderBrush = Brushes.Transparent;
            }
            MarkCard(SettingsBgCardAura, style == "aura");
            MarkCard(SettingsBgCardKinetic, style == "kinetic");
            MarkCard(SettingsBgCardWbw, style == "wordbyword");
            MarkCard(SettingsBgCardLens, style == "lens");
            MarkCard(SettingsBgCardSpotlight, style == "spotlight");
            MarkCard(SettingsBgCardTypewriter, style == "typewriter");
            MarkCard(SettingsBgCardSplit, style == "split");
            MarkCard(SettingsBgCardVinyl, style == "vinyl");
            MarkCard(SettingsBgCardSleeve, style == "sleeve");
            MarkCard(SettingsBgCardCassette, style == "cassette");
            MarkCard(SettingsBgCardCd, style == "cd");
            MarkCard(SettingsBgCardClassic, style == "classic");
            MarkCard(SettingsBgCardPoster, style == "poster");
            MarkCard(SettingsBgCardSpectrum, style == "spectrum");
        }
        finally
        {
            _wallpaperUiSync = false;
        }
    }

    private void WallpaperLyricsSwitch_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        if (_wallpaperUiSync) return;
        bool want = (sender as System.Windows.Controls.CheckBox)?.IsChecked == true;
        if (want) StartWallpaperLyrics(save: true);
        else StopWallpaperLyrics(save: true);
    }

    private void WallpaperHideIconsSwitch_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        if (_wallpaperUiSync) return;
        _settings.WallpaperHideIcons = WallpaperHideIconsSwitch.IsChecked == true;
        _settings.Save();
        SyncWallpaperIcons(_webWallpaper is { IsActive: true });
    }

    private void MusicBgStyleBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_wallpaperUiSync) return;
        int i = MusicBgStyleBox.SelectedIndex;
        if (i >= 0 && i < WallpaperStyles.Length)
            SetWallpaperLyricsStyle(WallpaperStyles[i].Id);
    }

    private void WallpaperBgMode_Checked(object sender, System.Windows.RoutedEventArgs e)
    {
        if (_wallpaperUiSync) return;
        if (sender is System.Windows.Controls.RadioButton { Tag: string mode })
        {
            _settings.WallpaperBgMode = NormalizeWallpaperBgMode(mode);
            _settings.Save();
            PushWallpaperLyricsTick(null, EventArgs.Empty);
        }
    }

    private void WallpaperTextSize_Checked(object sender, System.Windows.RoutedEventArgs e)
    {
        if (_wallpaperUiSync) return;
        if (sender is System.Windows.Controls.RadioButton { Tag: string sz })
        {
            _settings.WallpaperTextSize = NormalizeWallpaperTextSize(sz);
            _settings.Save();
            PushWallpaperLyricsTick(null, EventArgs.Empty);
        }
    }

    private void WallpaperStyle_Checked(object sender, System.Windows.RoutedEventArgs e)
    {
        if (_wallpaperUiSync) return;
        if (sender is System.Windows.Controls.RadioButton { Tag: string style })
            SetWallpaperLyricsStyle(style);
    }

    private void WallpaperStyleCard_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_wallpaperUiSync) return;
        if (sender is System.Windows.FrameworkElement { Tag: string style })
            SetWallpaperLyricsStyle(style);
    }

    private void ReconcileWallpaperTick(object? sender, EventArgs e)
    {
        _webWallpaper?.ReconcileZOrder();
        VizControl();
        if (_lastMedia?.IsPlaying != true) MemoryTrim.Trim();
    }

    private void PushWallpaperLyricsTick(object? sender, EventArgs e)
    {
        if (_webWallpaper is not { IsActive: true }) return;
        var m = _lastMedia;
        bool hasTrack = m is { Title.Length: > 0 };
        var pos = hasTrack ? LyricsPosition() : TimeSpan.Zero;

        if (!ReferenceEquals(_cachedArtRef, _lastArt))
        {
            _cachedArtRef = _lastArt;
            _cachedArtDataUri = EncodeArtDataUri(_lastArt);
            _cachedPalette = ExtractPalette(_lastArt, _albumColor);
        }

        var c = _albumColor ?? Color.FromRgb(0x63, 0x66, 0xF1);
        string accentHex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        string albumBg = _albumColor is { } ac
            ? $"#{Math.Clamp(6 + (int)(ac.R * 0.11), 6, 36):X2}{Math.Clamp(6 + (int)(ac.G * 0.11), 6, 36):X2}{Math.Clamp(8 + (int)(ac.B * 0.11), 8, 38):X2}"
            : "#09090B";

        bool playing = m?.IsPlaying == true;
        bool loading = hasTrack && _lyricsLoaded != _lyricsKey;
        string style = NormalizeWallpaperStyle(_settings.WallpaperLyricsStyle);
        string bgMode = NormalizeWallpaperBgMode(_settings.WallpaperBgMode);
        string textSize = NormalizeWallpaperTextSize(_settings.WallpaperTextSize);
        int lineCount = _currentLyrics is { Lines.Count: > 0 } lyr ? lyr.Lines.Count : 0;
        string linesSig = $"{_lyricsKey}|{lineCount}";
        double posSec = pos.TotalSeconds;
        double durSec = (m?.Duration ?? TimeSpan.Zero).TotalSeconds;

        // Skip redundant IPC & JSON allocation completely while paused/idle if nothing changed
        string idleSig = $"{_lyricsKey}|{m?.Title}|{m?.Artist}|{style}|{bgMode}|{textSize}|{accentHex}|{albumBg}|{loading}|{Math.Round(posSec, 1)}|{Math.Round(durSec, 1)}|{_cachedArtDataUri.Length}|{linesSig}";
        if (!playing && idleSig == _lastSentIdleSig) return;
        _lastSentIdleSig = playing ? null : idleSig;

        var payload = new Dictionary<string, object>(18)
        {
            ["key"] = _lyricsKey,
            ["title"] = m?.Title ?? "",
            ["artist"] = m?.Artist ?? "",
            ["accent"] = accentHex,
            ["albumBg"] = albumBg,
            ["bgMode"] = bgMode,
            ["textSize"] = textSize,
            ["palette"] = _cachedPalette,
            ["style"] = style,
            ["playing"] = playing,
            ["peak"] = playing ? _audio.Peak : 0f,
            ["loading"] = loading,
            ["pos"] = posSec,
            ["dur"] = durSec,
            ["emptyTitle"] = L.T("Ничего не играет"),
            ["emptySubtitle"] = L.T("Включите музыку в любом плеере"),
        };

        // Only transmit large PNG cover & lyrics array when they actually change (eliminates >99% IPC/GC churn)
        if (_cachedArtDataUri != _lastSentCoverUri)
        {
            _lastSentCoverUri = _cachedArtDataUri;
            payload["cover"] = _cachedArtDataUri;
        }
        if (linesSig != _lastSentLinesSig)
        {
            _lastSentLinesSig = linesSig;
            payload["lines"] = _currentLyrics is { Lines.Count: > 0 } l
                ? l.Lines.Select(x => new { t = x.Time.TotalSeconds, text = x.Text }).ToArray()
                : Array.Empty<object>();
        }

        _webWallpaper.UpdateState(payload);
    }

    private static string[] ExtractPalette(BitmapSource? bmp, Color? fallback)
    {
        var fc = fallback ?? Color.FromRgb(0x63, 0x66, 0xF1);
        string[] def =
        [
            $"#{fc.R:X2}{fc.G:X2}{fc.B:X2}",
            $"#{Math.Clamp(fc.R + 40, 0, 255):X2}{Math.Clamp(fc.G + 20, 0, 255):X2}{Math.Clamp(fc.B + 50, 0, 255):X2}",
            $"#{Math.Clamp(fc.R / 2 + 20, 0, 255):X2}{Math.Clamp(fc.G / 2 + 20, 0, 255):X2}{Math.Clamp(fc.B / 2 + 24, 0, 255):X2}",
            "#E4E4E7"
        ];
        if (bmp == null) return def;
        try
        {
            var src = bmp.Format == PixelFormats.Bgra32 ? bmp : new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
            int w = src.PixelWidth, h = src.PixelHeight;
            if (w < 4 || h < 4) return def;
            int stride = w * 4;
            var px = new byte[stride * h];
            src.CopyPixels(px, stride, 0);

            var rects = new[]
            {
                (0, 0, w / 2, h / 2),
                (w / 2, 0, w, h / 2),
                (0, h / 2, w / 2, h),
                (w / 2, h / 2, w, h),
            };
            var result = new string[4];
            for (int q = 0; q < 4; q++)
            {
                var (x0, y0, x1, y1) = rects[q];
                long sr = 0, sg = 0, sb = 0, count = 0;
                int sx = Math.Max(1, (x1 - x0) / 10);
                int sy = Math.Max(1, (y1 - y0) / 10);
                for (int y = y0; y < y1; y += sy)
                {
                    int row = y * stride;
                    for (int x = x0; x < x1; x += sx)
                    {
                        int idx = row + x * 4;
                        sb += px[idx]; sg += px[idx + 1]; sr += px[idx + 2]; count++;
                    }
                }
                if (count == 0) result[q] = def[q];
                else result[q] = $"#{(int)(sr / count):X2}{(int)(sg / count):X2}{(int)(sb / count):X2}";
            }
            return result;
        }
        catch { return def; }
    }

    private static string EncodeArtDataUri(BitmapSource? bmp)
    {
        if (bmp == null) return "";
        try
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var ms = new MemoryStream();
            enc.Save(ms);
            return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
        }
        catch { return ""; }
    }
}
