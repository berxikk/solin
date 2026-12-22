using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Controls the 100% native WPF / Direct2D Desktop Lyrics & Music Wallpaper embedded strictly behind desktop icons.
/// Zero WebView2 / Chromium overhead.
/// </summary>
public partial class MainWindow
{
    private NativeWallpaperHost? _nativeWallpaper;
    private DispatcherTimer? _wallpaperTimer;
    private DispatcherTimer? _wallpaperZTimer;
    private bool _wallpaperUiSync;
    private bool _wallpaperHidIcons;
    private bool _wallpaperIconsWereVisible = true;
    private BitmapSource? _cachedArtRef;
    private Color[] _cachedPalette = [Color.FromRgb(0x63, 0x66, 0xF1), Color.FromRgb(0x3B, 0x82, 0xF6), Color.FromRgb(0xA8, 0x55, 0xF7), Color.FromRgb(0xE4, 0xE4, 0xE7)];
    private string? _cachedLinesKey;
    private WallpaperLyricLine[] _cachedLines = [];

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
        if (_nativeWallpaper is { IsActive: true })
            StopWallpaperLyrics(save: true);
        else
            StartWallpaperLyrics(save: true);
    }

    private void StartWallpaperLyrics(bool save = true)
    {
        if (_nativeWallpaper is { IsActive: true })
        {
            if (save) { _settings.WallpaperLyrics = true; _settings.Save(); }
            SyncWallpaperIcons(true);
            RefreshWallpaperLyricsUi();
            VizControl();
            return;
        }

        _nativeWallpaper = new NativeWallpaperHost();
        if (!_nativeWallpaper.Start())
        {
            _nativeWallpaper.Dispose();
            _nativeWallpaper = null;
            SyncWallpaperIcons(false);
            RefreshWallpaperLyricsUi();
            return;
        }

        if (save) { _settings.WallpaperLyrics = true; _settings.Save(); }
        SyncWallpaperIcons(true);

        _wallpaperTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _wallpaperTimer.Tick -= PushWallpaperLyricsTick;
        _wallpaperTimer.Tick += PushWallpaperLyricsTick;
        _wallpaperTimer.Start();

        _wallpaperZTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _wallpaperZTimer.Tick -= ReconcileWallpaperTick;
        _wallpaperZTimer.Tick += ReconcileWallpaperTick;
        _wallpaperZTimer.Start();

        PushWallpaperLyricsTick(null, EventArgs.Empty);
        RefreshWallpaperLyricsUi();
        VizControl();
        _ = Task.Delay(3500).ContinueWith(_ => MemoryTrim.Trim(force: true));
    }

    private void StopWallpaperLyrics(bool save = true)
    {
        _wallpaperTimer?.Stop();
        _wallpaperZTimer?.Stop();
        _nativeWallpaper?.Dispose();
        _nativeWallpaper = null;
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
        if (_nativeWallpaper is not { IsActive: true })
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

            bool on = _nativeWallpaper is { IsActive: true };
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
        SyncWallpaperIcons(_nativeWallpaper is { IsActive: true });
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
        _nativeWallpaper?.ReconcileZOrder();
        VizControl();
        if (_lastMedia?.IsPlaying != true) MemoryTrim.Trim();
    }

    private void PushWallpaperLyricsTick(object? sender, EventArgs e)
    {
        if (_nativeWallpaper is not { IsActive: true }) return;
        var m = _lastMedia;
        bool hasTrack = m is { Title.Length: > 0 };
        var pos = hasTrack ? LyricsPosition() : TimeSpan.Zero;

        if (!ReferenceEquals(_cachedArtRef, _lastArt))
        {
            _cachedArtRef = _lastArt;
            _cachedPalette = ExtractPaletteColors(_lastArt, _albumColor);
        }

        var accent = _albumColor ?? Color.FromRgb(0x63, 0x66, 0xF1);
        var albumBg = _albumColor is { } ac
            ? Color.FromRgb(
                (byte)Math.Clamp(6 + (int)(ac.R * 0.11), 6, 36),
                (byte)Math.Clamp(6 + (int)(ac.G * 0.11), 6, 36),
                (byte)Math.Clamp(8 + (int)(ac.B * 0.11), 8, 38))
            : Color.FromRgb(9, 9, 11);

        int lineCount = _currentLyrics is { Lines.Count: > 0 } lyr ? lyr.Lines.Count : 0;
        string linesKey = $"{_lyricsKey}|{lineCount}";
        if (linesKey != _cachedLinesKey)
        {
            _cachedLinesKey = linesKey;
            _cachedLines = _currentLyrics is { Lines.Count: > 0 } l
                ? l.Lines.Select(x => new WallpaperLyricLine(x.Time.TotalSeconds, x.Text)).ToArray()
                : [];
        }

        bool playing = m?.IsPlaying == true;
        _nativeWallpaper.UpdateState(new WallpaperState(
            Key: _lyricsKey,
            Title: m?.Title ?? "",
            Artist: m?.Artist ?? "",
            Cover: _lastArt,
            Accent: accent,
            AlbumBg: albumBg,
            BgMode: NormalizeWallpaperBgMode(_settings.WallpaperBgMode),
            TextSize: NormalizeWallpaperTextSize(_settings.WallpaperTextSize),
            Palette: _cachedPalette,
            Style: NormalizeWallpaperStyle(_settings.WallpaperLyricsStyle),
            Playing: playing,
            Peak: playing ? _audio.Peak : 0f,
            Loading: hasTrack && _lyricsLoaded != _lyricsKey,
            PosSec: pos.TotalSeconds,
            DurSec: (m?.Duration ?? TimeSpan.Zero).TotalSeconds,
            EmptyTitle: L.T("Ничего не играет"),
            EmptySubtitle: L.T("Включите музыку в любом плеере"),
            Lines: _cachedLines));
    }

    private static Color[] ExtractPaletteColors(BitmapSource? bmp, Color? fallback)
    {
        var fc = fallback ?? Color.FromRgb(0x63, 0x66, 0xF1);
        Color[] def =
        [
            fc,
            Color.FromRgb((byte)Math.Clamp(fc.R + 40, 0, 255), (byte)Math.Clamp(fc.G + 20, 0, 255), (byte)Math.Clamp(fc.B + 50, 0, 255)),
            Color.FromRgb((byte)Math.Clamp(fc.R / 2 + 20, 0, 255), (byte)Math.Clamp(fc.G / 2 + 20, 0, 255), (byte)Math.Clamp(fc.B / 2 + 24, 0, 255)),
            Color.FromRgb(0xE4, 0xE4, 0xE7)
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
            var result = new Color[4];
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
                result[q] = count == 0 ? def[q] : Color.FromRgb((byte)(sr / count), (byte)(sg / count), (byte)(sb / count));
            }
            return result;
        }
        catch { return def; }
    }
}
